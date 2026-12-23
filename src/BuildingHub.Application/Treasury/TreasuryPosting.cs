using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Application.Ledger;
using BuildingHub.Contracts.Errors;
using BuildingHub.Contracts.Treasury;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Ledger;
using BuildingHub.Domain.People;
using BuildingHub.Domain.Treasury;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Application.Treasury;

/// <summary>What every record of the treasury does the same way (R-0012, R-0007 FR-3): it is posted in the transaction that
/// saves it, and taken back once by a reversing entry. Money that must not go below zero is checked after posting, under
/// <see cref="LockLimitsAsync"/>, so two requests at once cannot both pass.</summary>
public sealed class TreasuryPosting(IAppDb db, LedgerPostingService posting, ILedgerLocks locks, Idempotency idempotency, AuditLog audit, TimeProvider clock)
{
    public async Task<DateOnly> TodayAsync(CancellationToken cancellationToken) =>
        (await db.Buildings.AsNoTracking().SingleAsync(cancellationToken)).DateOf(clock.GetUtcNow());

    /// <summary>Lets one record at a time pass a check of what is left. A year's entry number does not do: two open years have
    /// one each. Called before anything is posted, so locks are always taken in the same order.</summary>
    internal Task LockLimitsAsync(CancellationToken cancellationToken) => locks.LockFiscalYearsAsync(cancellationToken);

    /// <summary>Saves the new <paramref name="record"/>, posts its entry and links the two. Posting errors name lines, which
    /// the caller did not send: a missing bank account is reported on <paramref name="moneyField"/>, a deactivated account on
    /// <paramref name="accountField"/>.</summary>
    internal async Task<Result<JournalEntry>> PostAsync<T>(T record, JournalEntryDraft draft, string? moneyField, string? accountField, CancellationToken cancellationToken)
        where T : TrackedEntity, ITreasuryRecord
    {
        await db.SaveAsync(cancellationToken);
        var posted = await posting.PostAsync(draft with { Source = new JournalSource(typeof(T).Name, record.Id) }, cancellationToken);
        if (!posted.IsSuccess)
        {
            return Result.Failure<JournalEntry>([.. posted.Errors
                .Select(e => e with
                {
                    Field = e.Code switch
                    {
                        TreasuryErrors.BankAccountRequired => moneyField,
                        LedgerErrors.AccountInactive => accountField,
                        _ => null,
                    },
                })
                .Distinct()]);
        }

        record.PostedAs(posted.Value.Id);
        await db.SaveAsync(cancellationToken);
        return posted;
    }

    /// <summary>Takes a record back (R-0012 FR-1 to FR-3). <paramref name="check"/> refuses it before, and
    /// <paramref name="after"/> after the reversing entry was posted, which then is not.</summary>
    internal async Task<Result<long>> ReverseAsync<T>(
        IQueryable<T> records,
        string operation,
        long id,
        ReverseRecordRequest input,
        Guid key,
        CancellationToken cancellationToken,
        Func<T, DomainError?>? check = null,
        Func<T, CancellationToken, Task<DomainError?>>? after = null)
        where T : TrackedEntity, ITreasuryRecord
    {
        ArgumentNullException.ThrowIfNull(input);
        var errors = new List<DomainError>();
        var reason = TextRules.RequiredText(input.Reason, JournalEntry.DescriptionMaxLength, "reason", errors);
        if (errors.Count > 0)
        {
            return Result.Failure<long>(errors);
        }

        try
        {
            return await idempotency.RunAsync(
                operation,
                key,
                new { id, input.Date, reason },
                async token =>
                {
                    if (await records.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id, token) is not { } record)
                    {
                        return new DomainError(ErrorCodes.NotFound);
                    }

                    if (check?.Invoke(record) is { } refused)
                    {
                        return refused;
                    }

                    if (after is not null)
                    {
                        await LockLimitsAsync(token);
                    }

                    var reversed = await posting.ReverseAsync(record.JournalEntryId!.Value, input.Date, reason, token);
                    if (!reversed.IsSuccess)
                    {
                        return Result.Failure<long>(reversed.Errors);
                    }

                    if (after is not null && await after(record, token) is { } undone)
                    {
                        return undone;
                    }

                    audit.Record(operation, typeof(T).Name, id, new { ReversalId = reversed.Value.Id, ReversalNumber = reversed.Value.Number, input.Date, Reason = reason });
                    await db.SaveAsync(token);
                    return Result.Success(id);
                },
                cancellationToken);
        }
        catch (DbUpdateException e) when (posting.IsReversedMeanwhile(e))
        {
            return new DomainError(LedgerErrors.AlreadyReversed);
        }
    }

    /// <summary>The entries that took <paramref name="entryIds"/> back, by the entry they reverse.</summary>
    internal async Task<IReadOnlyDictionary<long, RecordReversal>> ReversalsAsync(IEnumerable<long?> entryIds, CancellationToken cancellationToken)
    {
        var ids = entryIds.OfType<long>().ToList();
        return await db.JournalEntries.AsNoTracking()
            .Where(r => r.ReversesEntryId != null && ids.Contains(r.ReversesEntryId.Value))
            .ToDictionaryAsync(r => r.ReversesEntryId!.Value, r => new RecordReversal(r.Id, r.EntryDate, r.Description), cancellationToken);
    }

    /// <summary>Debits less credits of an account in each fund, over all years; of one management term when it is
    /// given.</summary>
    internal async Task<IReadOnlyDictionary<FundCode, long>> BalancesAsync(string accountCode, long? managementTermId, CancellationToken cancellationToken) =>
        await db.JournalLines.AsNoTracking()
            .Where(l => db.Accounts.Any(a => a.Id == l.AccountId && a.Code == accountCode) && (managementTermId == null || l.ManagementTermId == managementTermId))
            .Join(db.Funds, l => l.FundId, f => f.Id, (l, f) => new { f.Code, Net = l.DebitRials - l.CreditRials })
            .GroupBy(l => l.Code)
            .Select(g => new { g.Key, Net = g.Sum(l => l.Net) })
            .ToDictionaryAsync(g => g.Key, g => g.Net, cancellationToken);

    /// <summary>Checks amounts by fund: at least one, each fund once, each above zero.</summary>
    internal static List<(FundCode Fund, Money Amount)> Amounts(IReadOnlyList<FundAmount>? amounts, List<DomainError> errors)
    {
        var checkedAmounts = new List<(FundCode, Money)>();
        if (amounts is not { Count: > 0 })
        {
            errors.Add(new DomainError(TextRules.Required, "amounts"));
            return checkedAmounts;
        }

        var seen = new HashSet<FundCode>();
        for (var i = 0; i < amounts.Count; i++)
        {
            var before = errors.Count;
            var fund = (FundCode)(int)(amounts[i]?.Fund ?? (Contracts.Ledger.FundCode)(-1));
            if (!Enum.IsDefined(fund))
            {
                errors.Add(new DomainError(TextRules.InvalidFormat, $"amounts[{i}].fund"));
            }
            else if (!seen.Add(fund))
            {
                errors.Add(new DomainError(PeopleErrors.Duplicate, $"amounts[{i}].fund"));
            }

            TreasuryRules.CheckAmount(amounts[i]?.Amount ?? 0, $"amounts[{i}].amount", errors);
            if (errors.Count == before)
            {
                checkedAmounts.Add((fund, Money.FromRials(amounts[i].Amount)));
            }
        }

        return checkedAmounts;
    }

    /// <summary>Checks the block a record is for.</summary>
    internal async Task<DomainError?> CheckBlockAsync(long? blockId, CancellationToken cancellationToken) =>
        blockId is { } id && !await db.Blocks.AnyAsync(b => b.Id == id, cancellationToken) ? new DomainError(PeopleErrors.UnknownReference, "blockId") : null;
}
