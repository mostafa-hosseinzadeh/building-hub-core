namespace BuildingHub.Application.Ledger;

/// <summary>The row locks of the ledger, which each engine writes differently (ADR 0017). Both need a transaction and
/// hold until it ends.</summary>
public interface ILedgerLocks
{
    /// <summary>Waits until no other transaction of the building opens fiscal years.</summary>
    Task LockFiscalYearsAsync(CancellationToken cancellationToken);

    /// <summary>Takes the next entry number of a fiscal year. Other postings to the year wait until this transaction
    /// ends, and a rollback gives the number back, so numbers have no gaps (R-0007 FR-4).</summary>
    Task<long> TakeEntryNumberAsync(long fiscalYearId, CancellationToken cancellationToken);

    /// <summary>Waits until no other transaction posts to a fiscal year, and keeps new postings waiting, without taking
    /// a number. Take <see cref="LockFiscalYearsAsync"/> first when both are needed.</summary>
    Task LockEntryNumbersAsync(long fiscalYearId, CancellationToken cancellationToken);
}
