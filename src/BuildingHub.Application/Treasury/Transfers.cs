using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Treasury;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Ledger;
using BuildingHub.Domain.People;
using BuildingHub.Domain.Treasury;
using Microsoft.EntityFrameworkCore;
using MoneyAccountKind = BuildingHub.Domain.Treasury.MoneyAccountKind;
using TransferKind = BuildingHub.Domain.Treasury.TransferKind;

namespace BuildingHub.Application.Treasury;

/// <summary>Moves of the building's own money: cash into the bank (R-0011 FR-6) and between funds by a decision (R-0007
/// FR-8). Neither moves more than the fund has where the money leaves. The move to a new bank account is made by
/// <see cref="BankAccounts"/>.</summary>
public sealed class Transfers(IAppDb db, TreasuryPosting treasury, Idempotency idempotency, AuditLog audit)
{
    /// <summary>Transfers, the latest recorded first, or sorted by <c>date</c>.</summary>
    public async Task<Result<PagedList<TransferItem>>> ListAsync(string? sort, string? dir, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var parsed = ListQuery.Parse(sort, dir, page, pageSize, "date");
        if (!parsed.IsSuccess)
        {
            return Result.Failure<PagedList<TransferItem>>(parsed.Errors);
        }

        var query = parsed.Value;
        var transfers = db.Transfers.AsNoTracking();
        var sorted = (query.Sort, query.Descending) switch
        {
            ("date", true) => transfers.OrderByDescending(t => t.Date).ThenByDescending(t => t.Id),
            ("date", false) => transfers.OrderBy(t => t.Date).ThenBy(t => t.Id),
            (_, true) => transfers.OrderByDescending(t => t.Id),
            (_, false) => transfers.OrderBy(t => t.Id),
        };
        var total = await transfers.CountAsync(cancellationToken);
        var rows = await sorted.Skip(query.Skip).Take(query.PageSize).ToListAsync(cancellationToken);
        return new PagedList<TransferItem>(await DescribeAsync(rows, cancellationToken), query.Page, query.PageSize, total);
    }

    /// <summary>Puts cash in the bank. The balance of each fund stays the same (R-0011 AC-3).</summary>
    public async Task<Result<TransferItem>> DepositCashAsync(DepositCashRequest input, Guid key, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var errors = new List<DomainError>();
        var amounts = TreasuryPosting.Amounts(input.Amounts, errors);
        var note = TextRules.OptionalText(input.Note, JournalEntry.DescriptionMaxLength, "note", errors);
        if (errors.Count > 0)
        {
            return Result.Failure<TransferItem>(errors);
        }

        return await RecordAsync(
            "treasury.cash_deposited",
            key,
            input,
            input.Date,
            _ => Task.FromResult(Result.Success((
                Transfer.Record(TransferKind.CashDeposit, input.Date, Money.Sum(amounts.Select(a => a.Amount)), null),
                new JournalEntryDraft(input.Date, JournalEntryKind.CashDeposit, note ?? "", [.. amounts.SelectMany(a => new[]
                {
                    JournalLineDraft.Debit(ChartOfAccounts.Bank, a.Fund, a.Amount),
                    JournalLineDraft.Credit(ChartOfAccounts.CashBox, a.Fund, a.Amount),
                })])))),
            async token =>
            {
                var cash = await treasury.BalancesAsync(ChartOfAccounts.CashBox, null, token);
                var over = amounts.FindIndex(a => cash.GetValueOrDefault(a.Fund) < 0);
                return over < 0 ? null : new DomainError(TreasuryErrors.BalanceTooLow, $"amounts[{over}].amount");
            },
            cancellationToken);
    }

    /// <summary>Moves money between two funds inside one account; no money leaves the account.</summary>
    public async Task<Result<TransferItem>> MoveBetweenFundsAsync(MoveBetweenFundsRequest input, Guid key, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var errors = new List<DomainError>();
        var (from, to, heldIn) = ((FundCode)(int)input.From, (FundCode)(int)input.To, (MoneyAccountKind)(int)input.HeldIn);
        TreasuryRules.CheckAmount(input.Amount, "amount", errors);
        var note = TextRules.OptionalText(input.Note, JournalEntry.DescriptionMaxLength, "note", errors);
        Check(Enum.IsDefined(from), TextRules.InvalidFormat, "from");
        Check(Enum.IsDefined(to), TextRules.InvalidFormat, "to");
        Check(Enum.IsDefined(heldIn), TextRules.InvalidFormat, "heldIn");
        Check(from != to, PeopleErrors.Duplicate, "to");
        if (errors.Count > 0)
        {
            return Result.Failure<TransferItem>(errors);
        }

        return await RecordAsync(
            "treasury.moved_between_funds",
            key,
            input,
            input.Date,
            async token =>
            {
                if (await db.Decisions.AsNoTracking().SingleOrDefaultAsync(d => d.Id == input.DecisionId, token) is not { } decision)
                {
                    return new DomainError(PeopleErrors.UnknownReference, "decisionId");
                }

                if (input.Date < decision.DecisionDate)
                {
                    return new DomainError(PeopleErrors.OutOfRange, "date");
                }

                var amount = Money.FromRials(input.Amount);
                return Result.Success((
                    Transfer.Record(TransferKind.BetweenFunds, input.Date, amount, decision.Id),
                    new JournalEntryDraft(input.Date, JournalEntryKind.FundTransfer, note ?? decision.Title,
                    [
                        JournalLineDraft.Debit(ChartOfAccounts.BalanceAccountOf(from), from, amount),
                        JournalLineDraft.Credit(heldIn.LedgerAccount(), from, amount),
                        JournalLineDraft.Debit(heldIn.LedgerAccount(), to, amount),
                        JournalLineDraft.Credit(ChartOfAccounts.BalanceAccountOf(to), to, amount),
                    ])));
            },
            async token => (await treasury.BalancesAsync(heldIn.LedgerAccount(), null, token)).GetValueOrDefault(from) < 0
                ? new DomainError(TreasuryErrors.BalanceTooLow, "amount")
                : null,
            cancellationToken);

        void Check(bool valid, string code, string field)
        {
            if (!valid)
            {
                errors.Add(new DomainError(code, field));
            }
        }
    }

    public async Task<Result<TransferItem>> ReverseAsync(long id, ReverseRecordRequest input, Guid key, CancellationToken cancellationToken) =>
        await GetAsync(
            await treasury.ReverseAsync(
                db.Transfers,
                "treasury.transfer_reversed",
                id,
                input,
                key,
                cancellationToken,
                t => t.Kind == TransferKind.AccountReplacement ? new DomainError(TreasuryErrors.TransferNotReversible) : null),
            cancellationToken);

    /// <summary>Saves and posts the transfer that <paramref name="build"/> makes, unless <paramref name="after"/> refuses what
    /// it left behind.</summary>
    private async Task<Result<TransferItem>> RecordAsync(
        string operation,
        Guid key,
        object input,
        DateOnly date,
        Func<CancellationToken, Task<Result<(Transfer Transfer, JournalEntryDraft Draft)>>> build,
        Func<CancellationToken, Task<DomainError?>> after,
        CancellationToken cancellationToken)
    {
        var recorded = await idempotency.RunAsync(
            operation,
            key,
            input,
            async token =>
            {
                if (date > await treasury.TodayAsync(token))
                {
                    return new DomainError(PeopleErrors.OutOfRange, "date");
                }

                var built = await build(token);
                if (!built.IsSuccess)
                {
                    return Result.Failure<long>(built.Errors);
                }

                await treasury.LockLimitsAsync(token);
                var (transfer, draft) = built.Value;
                db.Transfers.Add(transfer);
                var posted = await treasury.PostAsync(transfer, draft, null, null, token);
                if (!posted.IsSuccess)
                {
                    return Result.Failure<long>(posted.Errors);
                }

                if (await after(token) is { } refused)
                {
                    return refused;
                }

                audit.Record(operation, nameof(Transfer), transfer.Id, new { transfer.Date, Amount = transfer.Amount.Rials, transfer.DecisionId, transfer.JournalEntryId });
                await db.SaveAsync(token);
                return Result.Success(transfer.Id);
            },
            cancellationToken);
        return await GetAsync(recorded, cancellationToken);
    }

    private async Task<Result<TransferItem>> GetAsync(Result<long> id, CancellationToken cancellationToken) => id.IsSuccess
        ? (await DescribeAsync([await db.Transfers.AsNoTracking().SingleAsync(t => t.Id == id.Value, cancellationToken)], cancellationToken))[0]
        : Result.Failure<TransferItem>(id.Errors);

    private async Task<IReadOnlyList<TransferItem>> DescribeAsync(List<Transfer> transfers, CancellationToken cancellationToken)
    {
        var entryIds = transfers.Select(t => t.JournalEntryId).OfType<long>().ToList();
        var descriptions = await db.JournalEntries.AsNoTracking().Where(e => entryIds.Contains(e.Id)).ToDictionaryAsync(e => e.Id, e => e.Description, cancellationToken);
        var reversals = await treasury.ReversalsAsync(transfers.Select(t => t.JournalEntryId), cancellationToken);
        var lines = (await db.JournalLines.AsNoTracking().Where(l => entryIds.Contains(l.JournalEntryId))
                .Join(db.Accounts.Where(a => a.Code == ChartOfAccounts.Bank || a.Code == ChartOfAccounts.CashBox), l => l.AccountId, a => a.Id, (l, _) => l)
                .Join(db.Funds, l => l.FundId, f => f.Id, (l, f) => new { l.JournalEntryId, l.MoneyAccountId, Fund = f.Code, Net = l.DebitRials - l.CreditRials })
                .ToListAsync(cancellationToken))
            .ToLookup(l => l.JournalEntryId);

        // A new account's lines are those of the account opened last.
        return [.. transfers.Select(t => new TransferItem(
            t.Id,
            (Contracts.Treasury.TransferKind)(int)t.Kind,
            t.Date,
            t.Amount.Rials,
            descriptions[t.JournalEntryId!.Value],
            [.. lines[t.JournalEntryId.Value]
                .Where(l => t.Kind switch
                {
                    TransferKind.CashDeposit => l.Net > 0,
                    TransferKind.AccountReplacement => l.MoneyAccountId == lines[t.JournalEntryId.Value].Max(m => m.MoneyAccountId),
                    _ => true,
                })
                .OrderBy(l => l.Fund)
                .Select(l => new FundAmount((Contracts.Ledger.FundCode)(int)l.Fund, l.Net))],
            t.DecisionId,
            t.JournalEntryId.Value,
            reversals.GetValueOrDefault(t.JournalEntryId.Value)))];
    }
}
