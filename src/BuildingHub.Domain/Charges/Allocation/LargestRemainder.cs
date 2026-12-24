using BuildingHub.Domain.Common;

namespace BuildingHub.Domain.Charges.Allocation;

/// <summary>Whole-rial arithmetic of the allocation. Products use 128 bits, so no amount or weight in range overflows.</summary>
internal static class LargestRemainder
{
    /// <summary>
    /// Splits <paramref name="total"/> by the weights: each share is floored, and the rials left go one by one to the
    /// largest remainders, the earlier one on a tie. The shares add up to the total (R-0008 FR-6).
    /// </summary>
    public static Money[] Split(Money total, IReadOnlyList<long> weights)
    {
        Int128 sum = 0;
        foreach (var weight in weights)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(weight);
            sum += weight;
        }

        ArgumentOutOfRangeException.ThrowIfNegative(total.Rials);
        ArgumentOutOfRangeException.ThrowIfZero(sum);
        var shares = new long[weights.Count];
        var remainders = new Int128[weights.Count];
        var left = total.Rials;
        for (var i = 0; i < shares.Length; i++)
        {
            var (quotient, remainder) = Int128.DivRem((Int128)total.Rials * weights[i], sum);
            (shares[i], remainders[i]) = ((long)quotient, remainder);
            left -= shares[i];
        }

        // Fewer rials are left than there are non-zero remainders. OrderByDescending is stable.
        foreach (var i in Enumerable.Range(0, shares.Length).OrderByDescending(i => remainders[i]).Take((int)left))
        {
            shares[i]++;
        }

        return [.. shares.Select(Money.FromRials)];
    }

    /// <summary><paramref name="amount"/> × <paramref name="numerator"/> / <paramref name="denominator"/> to the nearest
    /// rial, half a rial up.</summary>
    public static Money Part(Money amount, long numerator, long denominator) =>
        Money.FromRials(checked((long)((((Int128)amount.Rials * numerator * 2) + denominator) / ((Int128)denominator * 2))));

    /// <summary>What is missing from <paramref name="amount"/> to the next multiple of <paramref name="unit"/>; nothing
    /// for a unit of 0.</summary>
    public static Money ToNextMultiple(Money amount, long unit) =>
        unit == 0 || amount.Rials % unit == 0 ? Money.Zero : Money.FromRials(unit - (amount.Rials % unit));
}
