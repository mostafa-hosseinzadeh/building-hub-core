using BuildingHub.Domain.Charges.Allocation;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Ledger;

namespace BuildingHub.Domain.Charges;

public enum ObligationKind
{
    /// <summary>A tenure's share of a cost, rounding included.</summary>
    Charge,

    /// <summary>The collection buffer on a share, owed to the shortfall coverage reserve (R-0008 FR-7).</summary>
    Buffer,

    /// <summary>What the tenure owed a fund on the start day of the books (R-0032 FR-3).</summary>
    Opening,
}

/// <summary>A debt of one tenure (<c>Charges.Obligation</c>, ADR 0005). What is open on the receivables of the ledger is the
/// sum of the debts that are not cancelled, less what was paid.</summary>
public sealed class Obligation : TrackedEntity, ITenantOwned
{
    private Obligation()
    {
    }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public long TenureId { get; private set; }

    /// <summary>The line it comes from; null exactly for an opening debt.</summary>
    public long? ChargeLineId { get; private set; }

    public ObligationKind Kind { get; private set; }

    public FundCode Fund { get; private set; }

    /// <summary>Stored as a plain number so the database can sum it; use <see cref="Amount"/> in code.</summary>
    public long AmountRials { get; private set; }

    /// <summary>What payments settled; see <see cref="AmountRials"/>.</summary>
    public long PaidRials { get; private set; }

    public DateOnly DueDate { get; private set; }

    /// <summary>True when its charge was reversed, or a correction took the opening debt back.</summary>
    public bool IsCancelled { get; private set; }

    public Money Amount => Money.FromRials(AmountRials);

    public Money Paid => Money.FromRials(PaidRials);

    internal static IEnumerable<Obligation> Of(AllocatedLine line, TenureShare share, DateOnly dueDate)
    {
        // A share may be less than half a rial; nobody owes nothing.
        if (share.Charged.IsPositive)
        {
            yield return New(ObligationKind.Charge, line.Category.Fund, share.Charged);
        }

        if (share.Buffer.IsPositive)
        {
            yield return New(ObligationKind.Buffer, FundCode.ShortfallCoverage, share.Buffer);
        }

        Obligation New(ObligationKind kind, FundCode fund, Money amount) => new()
        {
            TenureId = share.TenureId,
            ChargeLineId = line.Line.Id,
            Kind = kind,
            Fund = fund,
            AmountRials = amount.Rials,
            DueDate = dueDate,
        };
    }

    /// <summary>An opening debt, due since the day it is owed.</summary>
    internal static Obligation OfOpening(OpeningFigure debt, DateOnly startDay) => new()
    {
        TenureId = debt.TenureId!.Value,
        Kind = ObligationKind.Opening,
        Fund = debt.Fund,
        AmountRials = debt.AmountRials,
        DueDate = debt.OwedSince ?? startDay,
    };

    /// <summary>Corrects an opening debt (R-0032 FR-9). The caller checked that no more than <paramref name="debt"/> was
    /// paid.</summary>
    internal void Correct(OpeningFigure debt, DateOnly startDay)
    {
        if (Kind != ObligationKind.Opening || debt.AmountRials < PaidRials)
        {
            throw new InvalidOperationException("Only an opening debt is corrected, down to what was paid.");
        }

        (AmountRials, DueDate) = (debt.AmountRials, debt.OwedSince ?? startDay);
    }

    internal void Cancel()
    {
        if (PaidRials != 0)
        {
            throw new InvalidOperationException("Payments are allocated to the debt.");
        }

        IsCancelled = true;
    }
}

/// <summary>A tenure's share of an issued line with what it was worked out from (<c>Charges.ChargeLineShare</c>, R-0008 FR-8),
/// so later corrections of areas, headcounts and moves do not change what was issued.</summary>
public sealed class ChargeLineShare : TrackedEntity, ITenantOwned
{
    private ChargeLineShare()
    {
        Basis = [];
    }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public long ChargeLineId { get; private set; }

    public long ApartmentId { get; private set; }

    public long TenureId { get; private set; }

    public decimal Weight { get; private set; }

    public IReadOnlyList<ShareBasis> Basis { get; private set; }

    public Money Share { get; private set; }

    public Money Rounding { get; private set; }

    public Money Buffer { get; private set; }

    public static ChargeLineShare Of(ChargeLine line, TenureShare share)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(share);
        return new ChargeLineShare
        {
            ChargeLineId = line.Id,
            ApartmentId = share.ApartmentId,
            TenureId = share.TenureId,
            Weight = share.Weight,
            Basis = share.Basis,
            Share = share.Share,
            Rounding = share.Rounding,
            Buffer = share.Buffer,
        };
    }
}
