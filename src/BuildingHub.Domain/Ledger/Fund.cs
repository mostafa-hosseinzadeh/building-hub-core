using BuildingHub.Domain.Common;

namespace BuildingHub.Domain.Ledger;

/// <summary>The four funds of every building (R-0007 FR-2). Every journal line belongs to one, and entries balance
/// within each.</summary>
public enum FundCode
{
    Owner,
    ResidentOperating,
    Reserve,
    ShortfallCoverage,
}

/// <summary>A fund of the building (<c>Ledger.Fund</c>), seeded with the building.</summary>
public sealed class Fund : TrackedEntity, ITenantOwned
{
    public const int NameMaxLength = 100;

    private Fund()
    {
        NameFa = "";
        NameEn = "";
    }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public FundCode Code { get; private set; }

    public string NameFa { get; private set; }

    public string NameEn { get; private set; }

    internal static Fund Seed(FundCode code, string nameFa, string nameEn) =>
        new() { Code = code, NameFa = nameFa, NameEn = nameEn };
}
