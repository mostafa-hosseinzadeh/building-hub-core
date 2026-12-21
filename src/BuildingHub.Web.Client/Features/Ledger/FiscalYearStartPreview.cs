using BuildingHub.Domain.Calendar;

namespace BuildingHub.Web.Client.Features.Ledger;

/// <summary>A period shown before a change of the fiscal year's start day is saved.</summary>
public sealed record PreviewPeriod(DateOnly Start, DateOnly End)
{
    /// <summary>Named like the server names years: <c>1406</c>, or <c>1406-1407</c> when it spans two.</summary>
    public string Label
    {
        get
        {
            var (first, last) = (SolarHijriCalendar.FromGregorian(Start).Year, SolarHijriCalendar.FromGregorian(End).Year);
            return first == last ? $"{first}" : $"{first}-{last}";
        }
    }
}

/// <summary>What a new start day of the fiscal year leads to (R-0007 FR-5), so the manager sees it before saving: the
/// gap-filler period after the last opened year, then the first year with the new start.</summary>
public sealed record FiscalYearStartPreview(PreviewPeriod Gap, PreviewPeriod FirstYear)
{
    /// <summary>The last day of a month a year may start on: every month of every year has it.</summary>
    public const int MaxStartDay = 29;

    /// <summary>Null when years start on that day already, or outside the official calendar.</summary>
    public static FiscalYearStartPreview? For(DateOnly lastOpenedEnd, int month, int day)
    {
        var gapStart = lastOpenedEnd.AddDays(1);
        if (!SolarHijriCalendar.TryFromGregorian(gapStart, out var first) || first.Year + 2 > SolarHijriCalendar.MaxYear || (first.Month, first.Day) == (month, day))
        {
            return null;
        }

        var year = StartIn(first.Year) > gapStart ? first.Year : first.Year + 1;
        return new FiscalYearStartPreview(
            new PreviewPeriod(gapStart, StartIn(year).AddDays(-1)),
            new PreviewPeriod(StartIn(year), StartIn(year + 1).AddDays(-1)));

        DateOnly StartIn(int solarYear) => SolarHijriCalendar.ToGregorian(SolarHijriDate.Create(solarYear, month, day));
    }
}
