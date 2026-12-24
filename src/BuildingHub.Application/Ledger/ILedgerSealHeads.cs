namespace BuildingHub.Application.Ledger;

/// <summary>The last entry of a fiscal year that a check has seen.</summary>
public sealed record SealHead(long Building, long FiscalYear, long Number, string Signature);

/// <summary>What the last check saw at the end of each fiscal year, kept outside the database (ADR 0025): entries removed
/// from the end of a year together with their copies and the counter leave no other trace.</summary>
public interface ILedgerSealHeads
{
    /// <summary>The recorded heads of a building; empty when nothing is recorded or there is no place to record it.</summary>
    Task<IReadOnlyList<SealHead>> OfBuildingAsync(long building, CancellationToken cancellationToken);

    /// <summary>Records <paramref name="head"/> in place of the one of its year.</summary>
    Task RecordAsync(SealHead head, CancellationToken cancellationToken);
}
