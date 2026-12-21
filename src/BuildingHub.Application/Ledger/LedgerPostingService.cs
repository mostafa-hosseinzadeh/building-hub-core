using BuildingHub.Application.Common;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Ledger;
using BuildingHub.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Application.Ledger;

/// <summary>
/// The only way money moves (ADR 0004): posts one balanced entry in the caller's transaction, together with the record
/// that caused it. Call it inside <see cref="IAppDb.InTransactionAsync{T}"/> and return its errors from there, so a
/// refused entry rolls back with everything else and leaves no gap in the entry numbers.
/// </summary>
public sealed class LedgerPostingService(IAppDb db, FiscalYears years, ILedgerLocks locks, IRequestContext request, TimeProvider clock)
{
    /// <summary>Posts <paramref name="draft"/> and saves it with the caller's pending changes. Refuses an entry that
    /// does not balance within each fund (R-0007 AC-1), an unknown or inactive account, and a date without a fiscal
    /// year or in a closed one (AC-4).</summary>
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

        // The year may be closed, or an account deactivated, while this waits for the number, so both are read once
        // the number is held: closing and deactivating take the same lock.
        var yearId = year.Value.Id;
        var number = await locks.TakeEntryNumberAsync(yearId, cancellationToken);
        if (await db.FiscalYears.AsNoTracking().AnyAsync(y => y.Id == yearId && y.Status == FiscalYearStatus.Closed, cancellationToken))
        {
            return new DomainError(LedgerErrors.PeriodClosed);
        }

        var codes = draft.Lines.Select(l => l.AccountCode).Distinct().ToList();
        var accounts = await db.Accounts.AsNoTracking().Where(a => codes.Contains(a.Code)).ToDictionaryAsync(a => a.Code, cancellationToken);
        var refused = RefusedAccounts(draft, accounts);
        if (refused.Count > 0)
        {
            return Result.Failure<JournalEntry>(refused);
        }

        var funds = await db.Funds.AsNoTracking().ToDictionaryAsync(f => f.Code, f => f.Id, cancellationToken);
        var term = await db.ManagementTerms.AsNoTracking().Where(t => t.EndedAt == null).Select(t => (long?)t.Id).SingleOrDefaultAsync(cancellationToken);
        var entry = JournalEntry.Post(
            draft, yearId, number, accounts.ToDictionary(a => a.Key, a => a.Value.Id), funds, clock.GetUtcNow(), request.UserId, term);
        db.JournalEntries.Add(entry);
        await db.SaveAsync(cancellationToken);
        return entry;
    }

    private static List<DomainError> RefusedAccounts(JournalEntryDraft draft, Dictionary<string, Account> accounts)
    {
        var errors = new List<DomainError>();
        for (var i = 0; i < draft.Lines.Count; i++)
        {
            var account = accounts.GetValueOrDefault(draft.Lines[i].AccountCode);
            if (account is null || (!account.IsActive && !draft.AllowsInactiveAccounts))
            {
                errors.Add(new DomainError(account is null ? PeopleErrors.UnknownReference : LedgerErrors.AccountInactive, $"lines[{i}].accountCode"));
            }
        }

        return errors;
    }
}
