using BuildingHub.Application.Common;
using BuildingHub.Contracts.Errors;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Ledger;
using BuildingHub.Domain.People;
using BuildingHub.Domain.Treasury;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Application.Ledger;

/// <summary>
/// The only way money moves (ADR 0004): posts one balanced entry in the caller's transaction, together with the record
/// that caused it. Call it inside <see cref="IAppDb.InTransactionAsync{T}"/> and return its errors from there, so a
/// refused entry rolls back with everything else and leaves no gap in the entry numbers.
/// </summary>
public sealed class LedgerPostingService(IAppDb db, FiscalYears years, ILedgerLocks locks, ILedgerSealKeys sealKeys, IRequestContext request, TimeProvider clock)
{
    private const string ReversesIndex = "IX_JournalEntry_ReversesEntryId";

    /// <summary>Posts <paramref name="draft"/> and saves it, with its signed copy (R-0030 FR-1) and the caller's pending changes. Refuses an entry that
    /// does not balance within each fund (R-0007 AC-1), an unknown or inactive account, the bank while the building has
    /// no bank account, and a date without a fiscal year or in a closed one (AC-4). Lines of the bank and the cash box go to
    /// the money account that is open now, whatever the date (R-0029 FR-5).</summary>
    public async Task<Result<JournalEntry>> PostAsync(JournalEntryDraft draft, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var invalid = draft.Validate();
        if (invalid.Count > 0)
        {
            return Result.Failure<JournalEntry>(invalid);
        }

        var year = await years.ForDateAsync(draft.Date, cancellationToken);
        if (!year.IsSuccess)
        {
            return Result.Failure<JournalEntry>(year.Errors);
        }

        // The year may be closed, an account deactivated or the bank account replaced while this waits for the number, so
        // they are read once the number is held: those changes take the same lock.
        var yearId = year.Value.Id;
        var number = await locks.TakeEntryNumberAsync(yearId, cancellationToken);
        if (await db.FiscalYears.AsNoTracking().AnyAsync(y => y.Id == yearId && y.Status == FiscalYearStatus.Closed, cancellationToken))
        {
            return new DomainError(LedgerErrors.PeriodClosed);
        }

        var codes = draft.Lines.Select(l => l.AccountCode).Distinct().ToList();
        var accounts = await db.Accounts.AsNoTracking().Where(a => codes.Contains(a.Code)).ToDictionaryAsync(a => a.Code, cancellationToken);
        var money = await db.MoneyAccounts.AsNoTracking().Where(a => a.ActiveTo == null)
            .ToDictionaryAsync(a => a.Kind.LedgerAccount(), a => a.Id, cancellationToken);
        var refused = RefusedAccounts(draft, accounts, money);
        if (refused.Count > 0)
        {
            return Result.Failure<JournalEntry>(refused);
        }

        var funds = await db.Funds.AsNoTracking().ToDictionaryAsync(f => f.Code, f => f.Id, cancellationToken);
        var term = await db.ManagementTerms.AsNoTracking().Where(t => t.EndedAt == null).Select(t => (long?)t.Id).SingleOrDefaultAsync(cancellationToken);
        var entry = JournalEntry.Post(
            draft, yearId, number, accounts.ToDictionary(a => a.Key, a => a.Value.Id), funds, money, clock.GetUtcNow(), request.UserId, term);
        db.JournalEntries.Add(entry);
        await db.SaveAsync(cancellationToken);
        await SealAsync(entry, accounts.Values.ToDictionary(a => a.Id, a => a.Code), funds.ToDictionary(f => f.Value, f => f.Key), cancellationToken);
        return entry;
    }

    /// <summary>Posts the entry that takes entry <paramref name="id"/> back, once, on a date on or after its own (R-0007 FR-3,
    /// AC-2). The caller decides whether the entry may be reversed from where it is, and turns a violation of
    /// <see cref="IsReversedMeanwhile"/> into <see cref="LedgerErrors.AlreadyReversed"/>.</summary>
    public async Task<Result<JournalEntry>> ReverseAsync(long id, DateOnly date, string reason, CancellationToken cancellationToken)
    {
        var entry = await db.JournalEntries.AsNoTracking().Include(e => e.Lines).SingleOrDefaultAsync(e => e.Id == id, cancellationToken);
        if (entry is null)
        {
            return new DomainError(ErrorCodes.NotFound);
        }

        if (await db.JournalEntries.AnyAsync(r => r.ReversesEntryId == id, cancellationToken))
        {
            return new DomainError(LedgerErrors.AlreadyReversed);
        }

        if (date < entry.EntryDate)
        {
            return new DomainError(PeopleErrors.OutOfRange, "date");
        }

        var codes = await db.Accounts.AsNoTracking().ToDictionaryAsync(a => a.Id, a => a.Code, cancellationToken);
        var funds = await db.Funds.AsNoTracking().ToDictionaryAsync(f => f.Id, f => f.Code, cancellationToken);
        var posted = await PostAsync(JournalEntryDraft.ReversalOf(entry, date, reason, codes, funds), cancellationToken);

        // The caller sent no lines, so a deactivated account is named without one.
        return posted.IsSuccess ? posted : Result.Failure<JournalEntry>([.. posted.Errors.Select(e => e with { Field = null })]);
    }

    /// <summary>True when someone else reversed the entry at the same moment.</summary>
    public bool IsReversedMeanwhile(DbUpdateException exception) => db.IsUniqueViolation(exception, ReversesIndex);

    /// <summary>Stores the signed copy once the entry has its ids. The lock on the year's numbers keeps the chain in order. A
    /// copy missing before this one does not stop the posting; the nightly check reports it.</summary>
    private async Task SealAsync(
        JournalEntry entry, Dictionary<long, string> accountCodes, Dictionary<long, FundCode> funds, CancellationToken cancellationToken)
    {
        var previous = await db.EntrySeals.AsNoTracking().Where(s => s.FiscalYearId == entry.FiscalYearId && s.Number == entry.Number - 1)
            .Select(s => s.Signature).SingleOrDefaultAsync(cancellationToken);
        db.EntrySeals.Add(EntrySeal.Of(entry, accountCodes, funds, sealKeys.CurrentKeyId, previous, sealKeys.Sign));
        await db.SaveAsync(cancellationToken);
    }

    private static List<DomainError> RefusedAccounts(JournalEntryDraft draft, Dictionary<string, Account> accounts, Dictionary<string, long> money)
    {
        var errors = new List<DomainError>();
        for (var i = 0; i < draft.Lines.Count; i++)
        {
            var account = accounts.GetValueOrDefault(draft.Lines[i].AccountCode);
            if (account is null || (!account.IsActive && !draft.AllowsInactiveAccounts))
            {
                errors.Add(new DomainError(account is null ? PeopleErrors.UnknownReference : LedgerErrors.AccountInactive, $"lines[{i}].accountCode"));
            }
            else if (ChartOfAccounts.HoldsMoney(account.Code) && !money.ContainsKey(account.Code))
            {
                errors.Add(new DomainError(TreasuryErrors.BankAccountRequired, $"lines[{i}].accountCode"));
            }
        }

        return errors;
    }
}
