using BuildingHub.Domain.Common;
using BuildingHub.Domain.People;
using BuildingHub.Domain.Rules;

namespace BuildingHub.Domain.Charges.Allocation;

/// <summary>A charge line to split (R-0008 FR-1 to FR-7).</summary>
/// <param name="Payer">Who pays the line's cost category.</param>
/// <param name="BlockId">The block whose apartments pay; null for the whole building (R-0028 FR-6).</param>
/// <param name="Settings">The settings of the rule version the line follows, or its own.</param>
/// <param name="Amount">The total to split; the amount of each apartment for <see cref="SplitMethod.Fixed"/>; not used
/// for <see cref="SplitMethod.ManualList"/>.</param>
/// <param name="ExemptApartmentIds">Apartments that do not pay.</param>
/// <param name="ManualAmounts">The amount per apartment id for <see cref="SplitMethod.ManualList"/>; an apartment that is
/// missing has no share.</param>
public sealed record AllocationLine(
    PayerRole Payer,
    long? BlockId,
    RuleSettings Settings,
    Money Amount,
    IReadOnlySet<long> ExemptApartmentIds,
    IReadOnlyDictionary<long, Money> ManualAmounts);

/// <summary>Days a share was worked out from. <paramref name="Value"/> is the area, the residents or the ratio on each of
/// them, and 1 where the method uses none.</summary>
public sealed record ShareBasis(DateRange Days, decimal Value, bool IsVacant);

/// <summary>What one tenure owes of a line. <paramref name="Weight"/> of <see cref="LineAllocation.TotalWeight"/> is its
/// part: the value on each day it pays for, less the vacancy reduction, added up.</summary>
/// <param name="ApartmentId">The apartment the share is for.</param>
/// <param name="TenureId">The tenure that owes it.</param>
/// <param name="TenureKind">An ownership owes a resident cost where no residency runs (R-0008 FR-13).</param>
/// <param name="Weight">The tenure's part of the total weight.</param>
/// <param name="Basis">The days and values behind the weight, for the preview (FR-8).</param>
/// <param name="Share">The exact share: the shares of a line add up to its total.</param>
/// <param name="Rounding">What rounding up adds, for the rounding account (FR-6).</param>
/// <param name="Buffer">The collection buffer, a debt of its own to the shortfall reserve (FR-7).</param>
public sealed record TenureShare(
    long ApartmentId,
    long TenureId,
    TenureKind TenureKind,
    decimal Weight,
    IReadOnlyList<ShareBasis> Basis,
    Money Share,
    Money Rounding,
    Money Buffer)
{
    /// <summary>What the tenure owes for the cost, without the buffer.</summary>
    public Money Charged => Share + Rounding;
}

/// <summary>Why an apartment of the line has no share.</summary>
public enum NoShareReason
{
    Exempt,
    Vacant,
    NoResidents,
    NotListed,
}

public sealed record ApartmentWithoutShare(long ApartmentId, NoShareReason Reason);

/// <summary>Why a line cannot be split. <paramref name="ApartmentId"/> and <paramref name="Days"/> say where, when it is
/// about one apartment.</summary>
public sealed record AllocationProblem(string Code, long? ApartmentId = null, DateRange? Days = null);

/// <summary>A line split among tenures, in the order of apartment numbers. With <see cref="Problems"/> there are no
/// shares.</summary>
public sealed record LineAllocation(
    IReadOnlyList<TenureShare> Shares,
    IReadOnlyList<ApartmentWithoutShare> WithoutShare,
    IReadOnlyList<AllocationProblem> Problems)
{
    public bool IsSuccess => Problems.Count == 0;

    public decimal TotalWeight => Shares.Sum(s => s.Weight);

    /// <summary>The line's total before rounding: the amount given, or the sum of the amounts per apartment.</summary>
    public Money Total => Money.Sum(Shares.Select(s => s.Share));

    public Money TotalRounding => Money.Sum(Shares.Select(s => s.Rounding));

    public Money TotalBuffer => Money.Sum(Shares.Select(s => s.Buffer));
}
