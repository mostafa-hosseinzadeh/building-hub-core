using System.Text.Json;
using BuildingHub.Application.Access;
using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Application.Ledger;
using BuildingHub.Application.People;
using BuildingHub.Contracts.Errors;
using BuildingHub.Contracts.People;
using BuildingHub.Contracts.Treasury;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Ledger;
using BuildingHub.Domain.People;
using BuildingHub.Domain.Treasury;
using Microsoft.EntityFrameworkCore;
using DomainNumberKind = BuildingHub.Domain.People.BankNumberKind;
using MoneyAccountKind = BuildingHub.Domain.Treasury.MoneyAccountKind;
using TransferKind = BuildingHub.Domain.Treasury.TransferKind;

namespace BuildingHub.Application.Treasury;

/// <summary>
/// The building's bank account (R-0012 FR-4, R-0029 FR-1 to FR-6): one at a time, replaced rather than deleted. Every change
/// needs a current TOTP code, is audited with the numbers masked and is shown to the auditor for 30 days. The endpoints
/// allow changes to the active manager only.
/// </summary>
public sealed class BankAccounts(
    IAppDb db,
    AuditLog audit,
    TotpStepUp totp,
    IUserAccounts users,
    PaymentDetails payments,
    TreasuryPosting treasury,
    ILedgerLocks locks,
    Idempotency idempotency,
    TimeProvider clock)
{
    public const string OpenIndex = "IX_MoneyAccount_Open";

    private const string ActionPrefix = "bank_account.";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>The banks to choose from (R-0029 FR-2), by Persian name.</summary>
    public async Task<IReadOnlyList<BankItem>> ListBanksAsync(CancellationToken cancellationToken) =>
        [.. (await db.Banks.AsNoTracking().OrderBy(b => b.NameFa).ToListAsync(cancellationToken)).Select(Item)];

    /// <summary>The bank accounts, the one in use first.</summary>
    public async Task<IReadOnlyList<BankAccountItem>> ListAsync(CancellationToken cancellationToken)
    {
        var accounts = await db.MoneyAccounts.AsNoTracking().Where(a => a.Kind == MoneyAccountKind.Bank).OrderByDescending(a => a.Id).ToListAsync(cancellationToken);
        var ids = accounts.Select(a => a.Id).ToList();
        var numbers = (await db.MoneyAccountNumbers.AsNoTracking().Where(n => ids.Contains(n.MoneyAccountId)).ToListAsync(cancellationToken)).ToLookup(n => n.MoneyAccountId);
        var banks = await db.Banks.AsNoTracking().ToDictionaryAsync(b => b.Id, cancellationToken);
        var balances = await db.JournalLines.AsNoTracking().Where(l => l.MoneyAccountId != null && ids.Contains(l.MoneyAccountId.Value))
            .GroupBy(l => l.MoneyAccountId!.Value)
            .Select(g => new { g.Key, Net = g.Sum(l => l.DebitRials - l.CreditRials) })
            .ToDictionaryAsync(g => g.Key, g => g.Net, cancellationToken);
        return [.. accounts.Select(a => new BankAccountItem(
            a.Id,
            Item(banks[a.BankId!.Value]),
            Number(a.Id, DomainNumberKind.Account)!,
            Number(a.Id, DomainNumberKind.Iban),
            Number(a.Id, DomainNumberKind.Card),
            a.BranchName,
            a.BranchCode,
            a.Holders,
            a.Reserve.Rials,
            a.OpeningBankBalance.Rials,
            a.OpeningBuildingBalance.Rials,
            a.OpeningPersonalBalance.Rials,
            a.ActiveFrom,
            a.ActiveTo,
            balances.GetValueOrDefault(a.Id)))];

        BankAccountNumber? Number(long accountId, DomainNumberKind kind) => numbers[accountId].SingleOrDefault(n => n.Kind == kind) is { } number
            ? new BankAccountNumber(payments.SeesNumbers ? number.Value : null, number.Last4)
            : null;
    }

    /// <summary>Adds the first bank account (R-0029 FR-6). A building that has one replaces it (R-0012 AC-2).</summary>
    public async Task<Result<IReadOnlyList<BankAccountItem>>> AddAsync(SaveBankAccountRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var check = await CheckAsync(input, cancellationToken);
        if (!check.IsSuccess)
        {
            return Result.Failure<IReadOnlyList<BankAccountItem>>(check.Errors);
        }

        if (await totp.CheckAsync(new SecondFactor(input.TotpCode, input.ApprovalId, ApprovalPurpose.AddBankAccount, null), cancellationToken) is { } refused)
        {
            return refused;
        }

        try
        {
            var added = await db.InTransactionAsync(
                async token =>
                {
                    await treasury.LockLimitsAsync(token);
                    if (await db.MoneyAccounts.AnyAsync(a => a.Kind == MoneyAccountKind.Bank && a.ActiveTo == null, token))
                    {
                        return new DomainError(TreasuryErrors.OneActiveBankAccount);
                    }

                    // Before the books start, the balance is the one of their start day (R-0032 FR-4).
                    var building = await db.Buildings.AsNoTracking().SingleAsync(token);
                    var account = await OpenAsync(check.Value, building.IsLive ? await treasury.TodayAsync(token) : building.GoLiveDate, token);
                    Record(BankAccountAction.Added, account.Id, [], Masked(check.Value), []);
                    await db.SaveAsync(token);
                    return Result.Success(account.Id);
                },
                cancellationToken);
            return added.IsSuccess ? Result.Success(await ListAsync(cancellationToken)) : Result.Failure<IReadOnlyList<BankAccountItem>>(added.Errors);
        }
        catch (DbUpdateException e) when (db.IsUniqueViolation(e, OpenIndex))
        {
            // Another one was added at the same moment.
            return new DomainError(TreasuryErrors.OneActiveBankAccount);
        }
    }

    /// <summary>Corrects the details of the account in use.</summary>
    public async Task<Result<IReadOnlyList<BankAccountItem>>> UpdateAsync(long id, SaveBankAccountRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var check = await CheckAsync(input, cancellationToken);
        if (!check.IsSuccess)
        {
            return Result.Failure<IReadOnlyList<BankAccountItem>>(check.Errors);
        }

        if (await totp.CheckAsync(new SecondFactor(input.TotpCode, input.ApprovalId, ApprovalPurpose.UpdateBankAccount, id), cancellationToken) is { } refused)
        {
            return refused;
        }

        try
        {
            var changed = await db.InTransactionAsync(token => UpdateAsync(id, check.Value, token), cancellationToken);
            return changed.IsSuccess ? Result.Success(await ListAsync(cancellationToken)) : Result.Failure<IReadOnlyList<BankAccountItem>>(changed.Errors);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new DomainError(ErrorCodes.Conflict);
        }
    }

    /// <summary>Puts a new account in the place of the one in use and moves all its money there, each fund's share by itself
    /// (R-0012 FR-4, R-0029 AC-8). The old account stays, closed and empty.</summary>
    public async Task<Result<IReadOnlyList<BankAccountItem>>> ReplaceAsync(long id, ReplaceBankAccountRequest input, Guid key, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (input.Account is null)
        {
            return new DomainError(TextRules.Required, "account");
        }

        var check = await CheckAsync(input.Account, cancellationToken);
        if (!check.IsSuccess)
        {
            return Result.Failure<IReadOnlyList<BankAccountItem>>([.. check.Errors.Select(e => e.Under("account"))]);
        }

        try
        {
            // The stored answer holds no number, and of these values only a hash is stored.
            var asked = new
            {
                id,
                input.Date,
                check.Value.BankId,
                check.Value.BranchName,
                check.Value.BranchCode,
                check.Value.HolderNames,
                Reserve = check.Value.Reserve.Rials,
                BankBalance = check.Value.BankBalance.Rials,
                BuildingBalance = check.Value.BuildingBalance.Rials,
                Numbers = check.Value.Numbers.OrderBy(n => n.Key).Select(n => $"{n.Key}:{n.Value}"),
            };
            var replaced = await idempotency.RunAsync(
                "bank_account.replace",
                key,
                asked,
                token => ReplaceAsync(id, input.Date, check.Value, token),
                cancellationToken,
                async token => (await totp.CheckAsync(new SecondFactor(input.Account.TotpCode, input.Account.ApprovalId, ApprovalPurpose.ReplaceBankAccount, id), token))?.Under("account"));
            return replaced.IsSuccess ? Result.Success(await ListAsync(cancellationToken)) : Result.Failure<IReadOnlyList<BankAccountItem>>(replaced.Errors);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new DomainError(ErrorCodes.Conflict);
        }
        catch (DbUpdateException e) when (db.IsUniqueViolation(e, OpenIndex))
        {
            return new DomainError(ErrorCodes.Conflict);
        }
    }

    /// <summary>The changes of the last 30 days, the latest first (R-0029 FR-4), read from the audit trail, which nobody can
    /// edit.</summary>
    public async Task<IReadOnlyList<BankAccountChange>> ListChangesAsync(CancellationToken cancellationToken)
    {
        var since = clock.GetUtcNow() - PaymentDetails.NoticeFor;
        var events = await db.AuditEvents.AsNoTracking()
            .Where(e => e.OccurredAt > since && e.EntityType == nameof(MoneyAccount))
            .OrderByDescending(e => e.Id)
            .Select(e => new { e.OccurredAt, e.UserId, e.Action, e.Changes })
            .ToListAsync(cancellationToken);
        var names = await users.FindManyAsync([.. events.Select(e => e.UserId).OfType<long>().Distinct()], cancellationToken);
        return [.. events.Select(e =>
        {
            var change = JsonSerializer.Deserialize<AuditedChange>(e.Changes!, Json)!;
            return new BankAccountChange(
                e.OccurredAt,
                e.OccurredAt + PaymentDetails.NoticeFor,
                e.UserId is { } by ? names.GetValueOrDefault(by)?.DisplayName : null,
                Enum.Parse<BankAccountAction>(e.Action[ActionPrefix.Length..], ignoreCase: true),
                change.AccountId,
                change.From,
                change.To,
                change.Fields);
        })];
    }

    private async Task<Result<CheckedBankAccount>> CheckAsync(SaveBankAccountRequest input, CancellationToken cancellationToken)
    {
        var bank = await db.Banks.AsNoTracking().SingleOrDefaultAsync(b => b.Id == input.BankId, cancellationToken);
        var check = MoneyAccount.Check(
            new BankAccountInput(
                input.BankId, input.AccountNumber, input.BranchName, input.BranchCode, input.HolderNames, input.Iban, input.CardNumber,
                input.Reserve, input.BankBalance, input.BuildingBalance),
            bank?.MaxReserve);
        return bank is null
            ? Result.Failure<CheckedBankAccount>([new DomainError(PeopleErrors.UnknownReference, "bankId"), .. check.Errors])
            : check;
    }

    /// <summary>Corrects the building's part of the opening balance together with the opening balances of the books, whose
    /// use case checked the TOTP code (R-0032 FR-9). The caller saves.</summary>
    internal async Task CorrectOpeningAsync(MoneyAccount account, Money part, CancellationToken token)
    {
        var numbers = Masked(await db.MoneyAccountNumbers.AsNoTracking().Where(n => n.MoneyAccountId == account.Id).ToListAsync(token));
        account.CorrectOpeningBuildingBalance(part);
        Record(BankAccountAction.Changed, account.Id, numbers, numbers, ["buildingBalance"]);
    }

    private async Task<Result<long>> UpdateAsync(long id, CheckedBankAccount input, CancellationToken token)
    {
        await treasury.LockLimitsAsync(token);
        if (await db.MoneyAccounts.SingleOrDefaultAsync(a => a.Id == id && a.Kind == MoneyAccountKind.Bank, token) is not { } account)
        {
            return new DomainError(ErrorCodes.NotFound);
        }

        if (!account.IsOpen)
        {
            return new DomainError(TreasuryErrors.BankAccountClosed);
        }

        // The opening balances of the books hold the same amount (R-0032 FR-4), so it is corrected there.
        if (input.BuildingBalance != account.OpeningBuildingBalance && await db.OpeningBalances.AnyAsync(o => o.BankAccountId == id, token))
        {
            return new DomainError(LedgerErrors.BooksStarted, "buildingBalance");
        }

        var numbers = await db.MoneyAccountNumbers.Where(n => n.MoneyAccountId == id).ToListAsync(token);
        var before = Masked(numbers);
        var fields = new List<string>();
        Compare("bank", account.BankId, input.BankId);
        Compare("branchName", account.BranchName, input.BranchName);
        Compare("branchCode", account.BranchCode, input.BranchCode);
        Compare("holderNames", account.HolderNames, input.HolderNames);
        Compare("reserve", account.Reserve, input.Reserve);
        Compare("bankBalance", account.OpeningBankBalance, input.BankBalance);
        Compare("buildingBalance", account.OpeningBuildingBalance, input.BuildingBalance);
        account.Change(input);
        foreach (var kind in Enum.GetValues<DomainNumberKind>())
        {
            var known = numbers.Find(n => n.Kind == kind);
            var wanted = input.Numbers.GetValueOrDefault(kind);
            if (known is not null && known.Value == wanted)
            {
                continue;
            }

            if (known is null && wanted is null)
            {
                continue;
            }

            fields.Add(kind switch { DomainNumberKind.Account => "accountNumber", DomainNumberKind.Iban => "iban", _ => "cardNumber" });
            if (wanted is null)
            {
                db.MoneyAccountNumbers.Remove(known!);
            }
            else if (known is null)
            {
                db.MoneyAccountNumbers.Add(MoneyAccountNumber.Of(id, kind, wanted));
            }
            else
            {
                known.Change(wanted);
            }
        }

        if (fields.Count > 0)
        {
            Record(BankAccountAction.Changed, id, before, Masked(input), fields);
        }

        await db.SaveAsync(token);
        return Result.Success(id);

        void Compare<T>(string field, T from, T to)
        {
            if (!EqualityComparer<T>.Default.Equals(from, to))
            {
                fields.Add(field);
            }
        }
    }

    private async Task<Result<long>> ReplaceAsync(long id, DateOnly date, CheckedBankAccount input, CancellationToken token)
    {
        // No entry may reach the old account while its balance moves: postings to every open year wait.
        await locks.LockFiscalYearsAsync(token);
        foreach (var year in await db.FiscalYears.AsNoTracking().Where(y => y.Status == FiscalYearStatus.Open).OrderBy(y => y.StartDate).Select(y => y.Id).ToListAsync(token))
        {
            await locks.LockEntryNumbersAsync(year, token);
        }

        if (await db.MoneyAccounts.SingleOrDefaultAsync(a => a.Id == id && a.Kind == MoneyAccountKind.Bank, token) is not { } old)
        {
            return new DomainError(ErrorCodes.NotFound);
        }

        if (!old.IsOpen)
        {
            return new DomainError(TreasuryErrors.BankAccountClosed);
        }

        var last = await db.JournalLines.AsNoTracking().Where(l => l.MoneyAccountId == id)
            .Join(db.JournalEntries, l => l.JournalEntryId, e => e.Id, (_, e) => (DateOnly?)e.EntryDate).MaxAsync(token);
        if (date < old.ActiveFrom || date < last || date > await treasury.TodayAsync(token))
        {
            return new DomainError(PeopleErrors.OutOfRange, "date");
        }

        var before = Masked(await db.MoneyAccountNumbers.AsNoTracking().Where(n => n.MoneyAccountId == id).ToListAsync(token));
        old.Close(date);
        await db.SaveAsync(token);
        var opened = await OpenAsync(input, date, token);

        var shares = (await db.JournalLines.AsNoTracking().Where(l => l.MoneyAccountId == id)
                .Join(db.Funds, l => l.FundId, f => f.Id, (l, f) => new { f.Code, Net = l.DebitRials - l.CreditRials })
                .GroupBy(l => l.Code)
                .Select(g => new { g.Key, Net = g.Sum(l => l.Net) })
                .ToListAsync(token))
            .Where(s => s.Net != 0).OrderBy(s => s.Key).ToList();
        if (shares.Count > 0)
        {
            var lines = shares.SelectMany(s =>
            {
                // A fund that is short in the bank stays short by the same amount.
                var amount = Money.FromRials(Math.Abs(s.Net));
                return new[]
                {
                    new JournalLineDraft(ChartOfAccounts.Bank, s.Key, s.Net > 0, amount) { MoneyAccountId = opened.Id },
                    new JournalLineDraft(ChartOfAccounts.Bank, s.Key, s.Net < 0, amount) { MoneyAccountId = id },
                };
            });
            var transfer = Transfer.Record(TransferKind.AccountReplacement, date, Money.FromRials(shares.Sum(s => s.Net)), null);
            db.Transfers.Add(transfer);
            var posted = await treasury.PostAsync(transfer, new JournalEntryDraft(date, JournalEntryKind.AccountTransfer, "", [.. lines]), null, null, token);
            if (!posted.IsSuccess)
            {
                return Result.Failure<long>(posted.Errors);
            }
        }

        Record(BankAccountAction.Replaced, opened.Id, before, Masked(input), []);
        await db.SaveAsync(token);
        return Result.Success(opened.Id);
    }

    private async Task<MoneyAccount> OpenAsync(CheckedBankAccount input, DateOnly from, CancellationToken token)
    {
        var account = MoneyAccount.OpenBank(input, from);
        db.MoneyAccounts.Add(account);
        await db.SaveAsync(token);
        db.MoneyAccountNumbers.AddRange(input.Numbers.Select(n => MoneyAccountNumber.Of(account.Id, n.Key, n.Value)));
        await db.SaveAsync(token);
        return account;
    }

    private void Record(BankAccountAction action, long id, IReadOnlyList<MaskedNumber> from, IReadOnlyList<MaskedNumber> to, IReadOnlyList<string> fields) =>
        audit.Record(ActionPrefix + action.ToString().ToLowerInvariant(), nameof(MoneyAccount), id, new AuditedChange(id, from, to, fields));

    private static List<MaskedNumber> Masked(CheckedBankAccount account) =>
        [.. account.Numbers.OrderBy(n => n.Key).Select(n => new MaskedNumber((Contracts.People.BankNumberKind)n.Key, BankNumbers.Last4(n.Value)))];

    private static List<MaskedNumber> Masked(IEnumerable<MoneyAccountNumber> numbers) =>
        [.. numbers.OrderBy(n => n.Kind).Select(n => new MaskedNumber((Contracts.People.BankNumberKind)n.Kind, n.Last4))];

    private static BankItem Item(Bank bank) => new(bank.Id, bank.NameFa, bank.NameEn, bank.MaxReserve.Rials);

    /// <summary>What the audit trail keeps: masked numbers and the names of fields, no holder names.</summary>
    private sealed record AuditedChange(long AccountId, IReadOnlyList<MaskedNumber> From, IReadOnlyList<MaskedNumber> To, IReadOnlyList<string> Fields);
}
