using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BuildingHub.Application.Access;
using BuildingHub.Application.Audit;
using BuildingHub.Application.Buildings;
using BuildingHub.Application.Common;
using BuildingHub.Application.People;
using BuildingHub.Application.Treasury;
using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Errors;
using BuildingHub.Contracts.Ledger;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.Charges;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Ledger;
using BuildingHub.Domain.People;
using BuildingHub.Domain.Treasury;
using Microsoft.EntityFrameworkCore;
using Building = BuildingHub.Domain.Buildings.Building;
using FiscalYearStatus = BuildingHub.Domain.Ledger.FiscalYearStatus;
using FundCode = BuildingHub.Domain.Ledger.FundCode;
using JournalEntryKind = BuildingHub.Domain.Ledger.JournalEntryKind;
using MoneyAccountKind = BuildingHub.Domain.Treasury.MoneyAccountKind;

namespace BuildingHub.Application.Ledger;

/// <summary>
/// The start of the building's books (R-0032): the manager fills in what the funds have and owe and what the tenures owe on
/// the start day, sees the balance sheet, and confirms it once with a TOTP code. That posts one opening entry per fund,
/// makes the opening debts and lets everything else be posted. While the initial period is open, figures are corrected with
/// a reason: the entry of each fund that changes is reversed and posted anew.
/// </summary>
public sealed class StartOfBooks(
    IAppDb db,
    LedgerPostingService posting,
    TreasuryPosting treasury,
    BankAccounts bankAccounts,
    IUserAccounts users,
    Idempotency idempotency,
    TotpStepUp totp,
    AuditLog audit,
    IRequestContext request,
    TimeProvider clock)
{
    public async Task<OpeningBalancesResponse> GetAsync(CancellationToken cancellationToken)
    {
        var building = await db.Buildings.AsNoTracking().SingleAsync(cancellationToken);
        var period = await db.FiscalYears.AsNoTracking().SingleAsync(y => y.StartDate <= building.GoLiveDate && building.GoLiveDate <= y.EndDate, cancellationToken);
        var opening = await db.OpeningBalances.AsNoTracking().Include(o => o.Figures).SingleOrDefaultAsync(cancellationToken) ?? OpeningBalances.Start();
        var bank = await BankAccountAsync(db.MoneyAccounts.AsNoTracking(), opening, cancellationToken);
        var tenures = await PayingTenure.FindAsync(db, opening.Figures.Select(f => f.TenureId).OfType<long>(), cancellationToken);
        var apartments = await ApartmentsAsync(tenures.Values.Select(t => t.ApartmentId), cancellationToken);
        var paid = await db.Obligations.AsNoTracking().Where(o => o.Kind == ObligationKind.Opening && !o.IsCancelled)
            .ToDictionaryAsync(o => (o.TenureId, o.Fund), o => o.PaidRials, cancellationToken);
        var entries = await EntriesAsync(cancellationToken);
        var terms = await TermUsersAsync(opening, cancellationToken);
        var people = await users.FindManyAsync([.. terms.Values.Append(opening.ConfirmedByUserId ?? 0).Where(id => id != 0).Distinct()], cancellationToken);
        return new OpeningBalancesResponse(
            !building.IsLive ? OpeningBalancesStatus.Draft
                : period.Status == FiscalYearStatus.Closed ? OpeningBalancesStatus.Closed
                : OpeningBalancesStatus.Confirmed,
            building.GoLiveDate,
            period.EndDate,
            opening.ConfirmedAt,
            opening.ConfirmedByUserId is { } by ? people.GetValueOrDefault(by)?.DisplayName : null,
            Fingerprint(building, opening),
            bank?.OpeningBuildingBalance.Rials,
            bank is null && opening.BankTotal.IsZero ? 0 : Difference(bank, opening),
            [.. opening.Sheet().Select(s => new OpeningFundItem(
                ToContract(s.Fund), s.Bank.Rials, s.CashBox.Rials, s.Debts.Rials, s.Credits.Rials, s.OwedToManagers.Rials, s.Balance.Rials,
                entries.TryGetValue(s.Fund, out var entry) ? entry : null))],
            Tenures(OpeningFigureKind.Debt),
            Tenures(OpeningFigureKind.Credit),
            [.. opening.Figures.Where(f => f.Kind == OpeningFigureKind.OwedToManager).OrderBy(f => f.ManagementTermId).ThenBy(f => f.Fund).Select(f =>
                new OpeningManagerItem(f.ManagementTermId!.Value, people.GetValueOrDefault(terms[f.ManagementTermId.Value])?.DisplayName, ToContract(f.Fund), f.Amount.Rials))]);

        IReadOnlyList<OpeningTenureItem> Tenures(OpeningFigureKind kind) =>
        [
            .. opening.Figures.Where(f => f.Kind == kind)
                .Select(f => (Figure: f, Tenure: tenures[f.TenureId!.Value]))
                .OrderBy(f => f.Tenure.ApartmentId).ThenBy(f => f.Tenure.Id).ThenBy(f => f.Figure.Fund)
                .Select(f => new OpeningTenureItem(
                    f.Tenure.Id,
                    apartments[f.Tenure.ApartmentId],
                    (Contracts.People.TenureKind)(int)f.Tenure.Kind,
                    f.Tenure.Payers,
                    ToContract(f.Figure.Fund),
                    f.Figure.Amount.Rials,
                    kind == OpeningFigureKind.Debt ? f.Figure.OwedSince ?? building.GoLiveDate : null,
                    kind == OpeningFigureKind.Debt ? paid.GetValueOrDefault((f.Tenure.Id, f.Figure.Fund)) : 0)),
        ];
    }

    /// <summary>Saves the figures of the draft in place of the ones there are (FR-7).</summary>
    public async Task<Result<OpeningBalancesResponse>> SaveAsync(OpeningFigures input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var saved = await db.InTransactionAsync<bool>(
            async token =>
            {
                await treasury.LockLimitsAsync(token);
                var building = await db.Buildings.AsNoTracking().SingleAsync(token);
                if (building.IsLive)
                {
                    return new DomainError(LedgerErrors.BooksStarted);
                }

                var figures = await ResolveAsync(input, building.GoLiveDate, token);
                if (!figures.IsSuccess)
                {
                    return Result.Failure<bool>(figures.Errors);
                }

                var opening = await FindOrStartAsync(token);
                opening.Fill(figures.Value);
                await db.SaveAsync(token);
                audit.Record("ledger.opening_balances_saved", nameof(OpeningBalances), opening.Id, new { Funds = Audited(opening.Sheet()) });
                await db.SaveAsync(token);
                return true;
            },
            cancellationToken);
        return await AnswerAsync(saved, cancellationToken);
    }

    /// <summary>Starts the books with the figures that were shown (FR-5, FR-7).</summary>
    public async Task<Result<OpeningBalancesResponse>> ConfirmAsync(ConfirmOpeningBalancesRequest input, Guid key, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        return await AnswerAsync(
            await idempotency.RunAsync(
                "ledger.opening_confirm",
                key,
                new { input.Fingerprint },
                token => ConfirmAsync(input.Fingerprint, token),
                cancellationToken,
                token => totp.CheckAsync(new SecondFactor(input.TotpCode, input.ApprovalId, ApprovalPurpose.ConfirmOpeningBalances, null), token)),
            cancellationToken);
    }

    /// <summary>Corrects confirmed figures while the initial period is open, with a reason (FR-9).</summary>
    public async Task<Result<OpeningBalancesResponse>> CorrectAsync(CorrectOpeningBalancesRequest input, Guid key, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var errors = new List<DomainError>();
        var reason = TextRules.RequiredText(input.Reason, JournalEntry.DescriptionMaxLength, "reason", errors);
        if (input.Figures is null)
        {
            errors.Add(new DomainError(TextRules.Required, "figures"));
        }

        if (input.BankBuildingBalance is < 0 || input.BankBuildingBalance > JournalLine.MaxAmount.Rials)
        {
            errors.Add(new DomainError(PeopleErrors.OutOfRange, "bankBuildingBalance"));
        }

        return errors.Count > 0
            ? Result.Failure<OpeningBalancesResponse>(errors)
            : await AnswerAsync(
                await idempotency.RunAsync(
                    "ledger.opening_correct",
                    key,
                    new { input.Figures, reason, input.Fingerprint, input.BankBuildingBalance },
                    token => CorrectAsync(input, reason, token),
                    cancellationToken,
                    token => totp.CheckAsync(new SecondFactor(input.TotpCode, input.ApprovalId, ApprovalPurpose.CorrectOpeningBalances, null), token)),
                cancellationToken);
    }

    private async Task<Result<bool>> ConfirmAsync(string fingerprint, CancellationToken token)
    {
        await treasury.LockLimitsAsync(token);
        var building = await db.Buildings.SingleAsync(token);
        if (building.IsLive)
        {
            return new DomainError(LedgerErrors.BooksStarted);
        }

        var opening = await FindOrStartAsync(token);
        if (!string.Equals(Fingerprint(building, opening), fingerprint, StringComparison.Ordinal))
        {
            return new DomainError(LedgerErrors.OpeningBalancesChanged);
        }

        var startDay = building.GoLiveDate;
        if (startDay > building.DateOf(clock.GetUtcNow()))
        {
            return new DomainError(PeopleErrors.OutOfRange, "startDate");
        }

        // The start day, or the dates of a tenure, may have changed since the figures were saved.
        if (await AfterStartAsync(opening, startDay, token) is { } late)
        {
            return late;
        }

        var bank = await BankAccountAsync(db.MoneyAccounts, opening, token);
        if (CheckBank(bank, opening) is { } refused)
        {
            return refused;
        }

        building.StartBooks();
        opening.Confirm(clock.GetUtcNow(), request.UserId!.Value, bank?.Id);
        foreach (var account in await db.MoneyAccounts.Where(a => a.ActiveTo == null).ToListAsync(token))
        {
            account.StartOn(startDay);
        }

        db.Obligations.AddRange(opening.Debts(startDay));
        await db.SaveAsync(token);

        var kinds = await KindsAsync(opening, token);
        var numbers = new List<long>();
        foreach (var fund in opening.Sheet().Select(s => s.Fund))
        {
            var posted = await posting.PostAsync(opening.Draft(fund, startDay, kinds, "")!, token);
            if (!posted.IsSuccess)
            {
                return Refused(posted.Errors);
            }

            numbers.Add(posted.Value.Number);
        }

        audit.Record("ledger.books_started", nameof(OpeningBalances), opening.Id, new
        {
            StartDate = startDay,
            Funds = Audited(opening.Sheet()),
            Figures = Audited(opening.Figures),
            Entries = numbers,
        });
        await db.SaveAsync(token);
        return true;
    }

    private async Task<Result<bool>> CorrectAsync(CorrectOpeningBalancesRequest input, string reason, CancellationToken token)
    {
        await treasury.LockLimitsAsync(token);
        var building = await db.Buildings.AsNoTracking().SingleAsync(token);
        if (!building.IsLive)
        {
            return new DomainError(LedgerErrors.BooksNotStarted);
        }

        // Books that started with imported history have no opening balances to correct (R-0015).
        if (await db.OpeningBalances.Include(o => o.Figures).SingleOrDefaultAsync(token) is not { } opening)
        {
            return new DomainError(ErrorCodes.NotFound);
        }

        if (!string.Equals(Fingerprint(building, opening), input.Fingerprint, StringComparison.Ordinal))
        {
            return new DomainError(LedgerErrors.OpeningBalancesChanged);
        }

        var startDay = building.GoLiveDate;
        if (await db.FiscalYears.AnyAsync(y => y.StartDate <= startDay && startDay <= y.EndDate && y.Status == FiscalYearStatus.Closed, token))
        {
            return new DomainError(LedgerErrors.PeriodClosed);
        }

        var resolved = await ResolveAsync(input.Figures, startDay, token);
        if (!resolved.IsSuccess)
        {
            return Result.Failure<bool>([.. resolved.Errors.Select(e => e.Under("figures"))]);
        }

        var figures = resolved.Value;
        var before = opening.Figures.ToDictionary(f => f.Key, f => f.Amount);
        var auditedBefore = Audited(opening.Figures);
        opening.Fill(figures);

        var bank = await BankAccountAsync(db.MoneyAccounts, opening, token);
        if (input.BankBuildingBalance is { } part)
        {
            if (bank is null)
            {
                return new DomainError(PeopleErrors.NotApplicable, "bankBuildingBalance");
            }

            if (bank.OpeningBuildingBalance.Rials != part)
            {
                await bankAccounts.CorrectOpeningAsync(bank, Money.FromRials(part), token);
            }
        }

        // An account added after the start holds nothing of the opening money until a figure says so.
        if (opening.BankAccountId is not null || !opening.BankTotal.IsZero)
        {
            if (CheckBank(bank, opening) is { } refused)
            {
                return refused;
            }

            opening.HeldIn(bank!.Id);
        }

        var debts = await db.Obligations.Where(o => o.Kind == ObligationKind.Opening && !o.IsCancelled).ToListAsync(token);
        var added = opening.CorrectDebts(debts, startDay, out var paid);
        if (paid.Count > 0)
        {
            return Result.Failure<bool>(await PaidErrorsAsync(paid, figures, token));
        }

        db.Obligations.AddRange(added);
        await db.SaveAsync(token);

        // Only the funds whose figures changed get other entries; a new day since when a debt is owed changes none.
        var after = opening.Figures.ToDictionary(f => f.Key, f => f.Amount);
        var changed = before.Keys.Union(after.Keys).Where(k => before.GetValueOrDefault(k) != after.GetValueOrDefault(k)).ToList();
        var kinds = await KindsAsync(opening, token);
        var entries = await EntriesAsync(token);
        var numbers = new List<long>();
        foreach (var fund in changed.Select(k => k.Fund).Distinct().Order())
        {
            if (entries.TryGetValue(fund, out var old))
            {
                var reversed = await posting.ReverseAsync(old, startDay, reason, token);
                if (!reversed.IsSuccess)
                {
                    return Refused(reversed.Errors);
                }

                numbers.Add(reversed.Value.Number);
            }

            if (opening.Draft(fund, startDay, kinds, reason) is { } draft)
            {
                var posted = await posting.PostAsync(draft, token);
                if (!posted.IsSuccess)
                {
                    return Refused(posted.Errors);
                }

                numbers.Add(posted.Value.Number);
            }
        }

        if (await OverpaidManagerAsync(changed, figures, token) is { } overpaid)
        {
            return overpaid;
        }

        audit.Record("ledger.opening_balances_corrected", nameof(OpeningBalances), opening.Id, new
        {
            Reason = reason,
            Before = auditedBefore,
            After = Audited(opening.Figures),
            input.BankBuildingBalance,
            Entries = numbers,
        });
        await db.SaveAsync(token);
        return true;
    }

    /// <summary>The figures with their default funds and terms, checked.</summary>
    private async Task<Result<List<OpeningFigureInput>>> ResolveAsync(OpeningFigures input, DateOnly startDay, CancellationToken token)
    {
        var errors = new List<DomainError>();
        var figures = new List<OpeningFigureInput>();
        var tenureIds = (input.Debts ?? []).Select(d => d?.TenureId ?? 0).Concat((input.Credits ?? []).Select(c => c?.TenureId ?? 0)).Distinct().ToList();
        var tenures = await db.Tenures.AsNoTracking().Where(t => tenureIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, token);
        var terms = await db.ManagementTerms.AsNoTracking().Select(t => new { t.Id, t.EndedAt }).ToListAsync(token);

        foreach (var (i, money) in (input.Money ?? []).Index())
        {
            var field = $"money[{i}]";
            if (Fund(money?.Fund, field) is { } fund)
            {
                figures.Add(new OpeningFigureInput(new OpeningFigureKey(OpeningFigureKind.Bank, fund), money!.Bank, null, field));
                figures.Add(new OpeningFigureInput(new OpeningFigureKey(OpeningFigureKind.CashBox, fund), money.CashBox, null, field));
            }
        }

        foreach (var (i, debt) in (input.Debts ?? []).Index())
        {
            AddTenure(OpeningFigureKind.Debt, $"debts[{i}]", debt?.TenureId, debt?.Fund, debt?.Amount, debt?.OwedSince);
        }

        foreach (var (i, credit) in (input.Credits ?? []).Index())
        {
            AddTenure(OpeningFigureKind.Credit, $"credits[{i}]", credit?.TenureId, credit?.Fund, credit?.Amount, null);
        }

        foreach (var (i, owed) in (input.OwedToManagers ?? []).Index())
        {
            var field = $"owedToManagers[{i}]";
            var term = terms.Find(t => owed?.ManagementTermId is { } id ? t.Id == id : t.EndedAt == null);
            if (term is null)
            {
                errors.Add(new DomainError(PeopleErrors.UnknownReference, field + ".managementTermId"));
            }

            if (Fund(owed?.Fund, field) is { } fund && term is not null)
            {
                figures.Add(new OpeningFigureInput(new OpeningFigureKey(OpeningFigureKind.OwedToManager, fund, ManagementTermId: term.Id), owed!.Amount, null, field));
            }
        }

        errors.AddRange(OpeningFigureInput.Check(figures, startDay));
        return errors.Count > 0 ? Result.Failure<List<OpeningFigureInput>>(errors) : figures;

        void AddTenure(OpeningFigureKind kind, string field, long? tenureId, Contracts.Ledger.FundCode? wanted, long? amount, DateOnly? owedSince)
        {
            if (tenures.GetValueOrDefault(tenureId ?? 0) is not { } tenure)
            {
                errors.Add(new DomainError(PeopleErrors.UnknownReference, field + ".tenureId"));
                return;
            }

            // Somebody who came later owed nothing on the start day; somebody who left before may.
            if (tenure.FromDate > startDay)
            {
                errors.Add(new DomainError(PeopleErrors.OutOfRange, field + ".tenureId"));
            }

            if (Fund(wanted ?? ToContract(tenure.Kind == TenureKind.Ownership ? FundCode.Owner : FundCode.ResidentOperating), field) is { } fund)
            {
                figures.Add(new OpeningFigureInput(new OpeningFigureKey(kind, fund, tenure.Id), amount ?? 0, owedSince, field));
            }
        }

        FundCode? Fund(Contracts.Ledger.FundCode? wanted, string field)
        {
            var fund = (FundCode)(int)(wanted ?? (Contracts.Ledger.FundCode)(-1));
            if (Enum.IsDefined(fund))
            {
                return fund;
            }

            errors.Add(new DomainError(TextRules.InvalidFormat, field + ".fund"));
            return null;
        }
    }

    private async Task<OpeningBalances> FindOrStartAsync(CancellationToken token)
    {
        if (await db.OpeningBalances.Include(o => o.Figures).SingleOrDefaultAsync(token) is { } found)
        {
            return found;
        }

        var started = OpeningBalances.Start();
        db.OpeningBalances.Add(started);
        return started;
    }

    /// <summary>The bank account that holds the opening money: the one the books started with, or the open one.</summary>
    private static Task<MoneyAccount?> BankAccountAsync(IQueryable<MoneyAccount> accounts, OpeningBalances opening, CancellationToken token)
    {
        var id = opening.BankAccountId;
        return accounts.SingleOrDefaultAsync(a => id == null ? a.Kind == MoneyAccountKind.Bank && a.ActiveTo == null : a.Id == id, token);
    }

    /// <summary>FR-4, AC-2.</summary>
    private static DomainError? CheckBank(MoneyAccount? bank, OpeningBalances opening) =>
        bank is null ? (opening.BankTotal.IsZero ? null : new DomainError(TreasuryErrors.BankAccountRequired))
        : Difference(bank, opening) is var difference && difference != 0 ? new DomainError(LedgerErrors.OpeningBankDiffers) { Difference = difference }
        : null;

    private static long Difference(MoneyAccount? bank, OpeningBalances opening) => ((bank?.OpeningBuildingBalance ?? Money.Zero) - opening.BankTotal).Rials;

    /// <summary>Names the apartments with a figure from after the start day.</summary>
    private async Task<DomainError?> AfterStartAsync(OpeningBalances opening, DateOnly startDay, CancellationToken token)
    {
        var ids = opening.Figures.Select(f => f.TenureId).OfType<long>().Distinct().ToList();
        var late = opening.Figures.Where(f => f.OwedSince > startDay).Select(f => f.TenureId!.Value).ToList();
        var apartments = await db.Tenures.AsNoTracking().Where(t => ids.Contains(t.Id) && (t.FromDate > startDay || late.Contains(t.Id)))
            .Select(t => t.ApartmentId).ToListAsync(token);
        return apartments.Count == 0 ? null : new DomainError(PeopleErrors.OutOfRange, "startDate") { Apartments = await NumbersAsync(apartments, token) };
    }

    private async Task<List<DomainError>> PaidErrorsAsync(IReadOnlyList<Obligation> paid, List<OpeningFigureInput> figures, CancellationToken token)
    {
        var errors = new List<DomainError>();
        var removed = new List<long>();
        foreach (var debt in paid)
        {
            if (figures.Find(f => f.Key == new OpeningFigureKey(OpeningFigureKind.Debt, debt.Fund, debt.TenureId)) is { } figure)
            {
                errors.Add(new DomainError(LedgerErrors.OpeningDebtPaid, $"figures.{figure.Field}.amount"));
            }
            else
            {
                removed.Add(debt.TenureId);
            }
        }

        if (removed.Count > 0)
        {
            var apartments = await db.Tenures.AsNoTracking().Where(t => removed.Contains(t.Id)).Select(t => t.ApartmentId).ToListAsync(token);
            errors.Add(new DomainError(LedgerErrors.OpeningDebtPaid, "figures.debts") { Apartments = await NumbersAsync(apartments, token) });
        }

        return errors;
    }

    /// <summary>A fund that paid a manager back cannot turn out to have owed them less than that.</summary>
    private async Task<DomainError?> OverpaidManagerAsync(List<OpeningFigureKey> changed, List<OpeningFigureInput> figures, CancellationToken token)
    {
        foreach (var term in changed.Where(k => k.Kind == OpeningFigureKind.OwedToManager).GroupBy(k => k.ManagementTermId))
        {
            var balances = await treasury.BalancesAsync(ChartOfAccounts.PayableToManager, term.Key, token);
            if (term.FirstOrDefault(k => balances.GetValueOrDefault(k.Fund) > 0) is { } over)
            {
                var field = figures.Find(f => f.Key == over) is { } figure ? figure.Field + ".amount" : "owedToManagers";
                return new DomainError(TreasuryErrors.MoreThanOwed, "figures." + field);
            }
        }

        return null;
    }

    /// <summary>The opening entry in force of each fund.</summary>
    private async Task<Dictionary<FundCode, long>> EntriesAsync(CancellationToken cancellationToken) => (await db.JournalEntries.AsNoTracking()
            .Where(e => e.Kind == JournalEntryKind.Opening && !db.JournalEntries.Any(r => r.ReversesEntryId == e.Id))
            .Join(db.JournalLines, e => e.Id, l => l.JournalEntryId, (e, l) => new { e.Id, l.FundId })
            .Join(db.Funds, l => l.FundId, f => f.Id, (l, f) => new { f.Code, l.Id })
            .Distinct().ToListAsync(cancellationToken))
        .ToDictionary(e => e.Code, e => e.Id);

    private Task<Dictionary<long, TenureKind>> KindsAsync(OpeningBalances opening, CancellationToken token)
    {
        var ids = opening.Figures.Select(f => f.TenureId).OfType<long>().Distinct().ToList();
        return db.Tenures.AsNoTracking().Where(t => ids.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.Kind, token);
    }

    private Task<Dictionary<long, long>> TermUsersAsync(OpeningBalances opening, CancellationToken cancellationToken)
    {
        var ids = opening.Figures.Select(f => f.ManagementTermId).OfType<long>().Distinct().ToList();
        return db.ManagementTerms.AsNoTracking().Where(t => ids.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.UserId, cancellationToken);
    }

    private async Task<Dictionary<long, string>> ApartmentsAsync(IEnumerable<long> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.Distinct().ToList();
        var blocks = await ShownBlocks.ByIdAsync(db, cancellationToken);
        return (await db.Apartments.AsNoTracking().Where(a => wanted.Contains(a.Id)).Select(a => new { a.Id, a.BlockId, a.Number }).ToListAsync(cancellationToken))
            .ToDictionary(a => a.Id, a => ApartmentLabel.Of(blocks.Find(a.BlockId)?.Name, a.Number));
    }

    private async Task<IReadOnlyList<string>> NumbersAsync(IEnumerable<long> apartmentIds, CancellationToken token) =>
        [.. (await ApartmentsAsync(apartmentIds, token)).OrderBy(a => a.Key).Select(a => a.Value)];

    private async Task<Result<OpeningBalancesResponse>> AnswerAsync(Result<bool> done, CancellationToken cancellationToken) =>
        done.IsSuccess ? await GetAsync(cancellationToken) : Result.Failure<OpeningBalancesResponse>(done.Errors);

    /// <summary>The manager sent no lines, so an error of the entry is named without one.</summary>
    private static Result<bool> Refused(IReadOnlyList<DomainError> errors) => Result.Failure<bool>([.. errors.Select(e => e with { Field = null }).Distinct()]);

    /// <summary>Identifies the start day and every figure, so that what is confirmed or corrected is what was shown.</summary>
    private static string Fingerprint(Building building, OpeningBalances opening)
    {
        var text = new StringBuilder().Append(CultureInfo.InvariantCulture, $"{building.GoLiveDate:yyyy-MM-dd}");
        foreach (var f in opening.Figures.OrderBy(f => f.Kind).ThenBy(f => f.Fund).ThenBy(f => f.TenureId).ThenBy(f => f.ManagementTermId))
        {
            text.Append(CultureInfo.InvariantCulture, $"|{f.Kind};{f.Fund};{f.TenureId};{f.ManagementTermId};{f.AmountRials};{f.OwedSince:yyyy-MM-dd}");
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    private static List<object> Audited(IReadOnlyList<OpeningFundSheet> sheet) => [.. sheet.Select(s => new
    {
        Fund = s.Fund.ToString(),
        Bank = s.Bank.Rials,
        CashBox = s.CashBox.Rials,
        Debts = s.Debts.Rials,
        Credits = s.Credits.Rials,
        OwedToManagers = s.OwedToManagers.Rials,
        Balance = s.Balance.Rials,
    })];

    private static List<object> Audited(IEnumerable<OpeningFigure> figures) => [.. figures.OrderBy(f => f.Kind).ThenBy(f => f.Id).Select(f => new
    {
        Kind = f.Kind.ToString(),
        Fund = f.Fund.ToString(),
        f.TenureId,
        f.ManagementTermId,
        Amount = f.AmountRials,
        f.OwedSince,
    })];

    private static Contracts.Ledger.FundCode ToContract(FundCode fund) => (Contracts.Ledger.FundCode)(int)fund;
}
