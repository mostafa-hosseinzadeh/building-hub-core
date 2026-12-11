using System.Globalization;

namespace BuildingHub.Domain.Common;

/// <summary>
/// An amount of money in whole Iranian rials. All arithmetic is checked: an overflow throws instead of wrapping.
/// Display in tomans (IRT) is a presentation concern; the domain always works in rials.
/// </summary>
public readonly record struct Money : IComparable<Money>
{
    private Money(long rials) => Rials = rials;

    public long Rials { get; }

    public static Money Zero { get; }

    public bool IsZero => Rials == 0;

    public bool IsPositive => Rials > 0;

    public bool IsNegative => Rials < 0;

    public static Money FromRials(long rials) => new(rials);

    public static Money operator +(Money left, Money right) => new(checked(left.Rials + right.Rials));

    public static Money operator -(Money left, Money right) => new(checked(left.Rials - right.Rials));

    public static Money operator -(Money value) => new(checked(-value.Rials));

    public static bool operator <(Money left, Money right) => left.Rials < right.Rials;

    public static bool operator >(Money left, Money right) => left.Rials > right.Rials;

    public static bool operator <=(Money left, Money right) => left.Rials <= right.Rials;

    public static bool operator >=(Money left, Money right) => left.Rials >= right.Rials;

    public static Money Add(Money left, Money right) => left + right;

    public static Money Subtract(Money left, Money right) => left - right;

    public static Money Negate(Money value) => -value;

    public static Money Sum(IEnumerable<Money> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var total = Zero;
        foreach (var value in values)
        {
            total += value;
        }

        return total;
    }

    public static Money Min(Money left, Money right) => left <= right ? left : right;

    public static Money Max(Money left, Money right) => left >= right ? left : right;

    public Money Multiply(long factor) => new(checked(Rials * factor));

    public int CompareTo(Money other) => Rials.CompareTo(other.Rials);

    /// <summary>Invariant text for logs and diagnostics, for example <c>1,250,000 IRR</c>. Not for display to users.</summary>
    public override string ToString() => Rials.ToString("#,0", CultureInfo.InvariantCulture) + " IRR";
}
