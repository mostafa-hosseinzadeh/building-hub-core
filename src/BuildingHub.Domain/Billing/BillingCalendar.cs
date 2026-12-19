using BuildingHub.Domain.Calendar;

namespace BuildingHub.Domain.Billing;

/// <summary>Which months subscription periods count in (owner's decision at the start of step T.5): chosen once when
/// the installation is set up, and fixed from then on.</summary>
public enum MonthBasis
{
    /// <summary>Solar Hijri months, through <see cref="SolarHijriCalendar"/>.</summary>
    Jalali,

    Gregorian,
}

/// <summary>The subscription periods a building can pay for (R-0026 FR-1).</summary>
public enum PeriodKind
{
    Monthly,
    Quarterly,
    Annual,
}

/// <summary>The length of subscription periods.</summary>
public static class BillingCalendar
{
    /// <summary>The months in one period of <paramref name="kind"/>.</summary>
    public static int Months(PeriodKind kind) => kind switch
    {
        PeriodKind.Monthly => 1,
        PeriodKind.Quarterly => 3,
        PeriodKind.Annual => 12,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>
    /// The last day of a period of <paramref name="months"/> months that starts on <paramref name="start"/>: the day
    /// before the same day of the month <paramref name="months"/> later, counted in the months of
    /// <paramref name="basis"/>. When that month is shorter, its last day stands in for the missing day; for example a
    /// Jalali month from 15 Mehr ends on 14 Aban, and one from 31 Shahrivar ends on 29 Mehr.
    /// </summary>
    public static DateOnly LastDay(MonthBasis basis, DateOnly start, int months)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(months);
        if (basis == MonthBasis.Gregorian)
        {
            return start.AddMonths(months).AddDays(-1);
        }

        var first = SolarHijriCalendar.FromGregorian(start);
        var index = (first.Year * 12) + (first.Month - 1) + months;
        var year = index / 12;
        var month = (index % 12) + 1;
        var day = Math.Min(first.Day, SolarHijriCalendar.DaysInMonth(year, month));
        return SolarHijriCalendar.ToGregorian(SolarHijriDate.Create(year, month, day)).AddDays(-1);
    }
}
