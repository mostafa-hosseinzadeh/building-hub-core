using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using BuildingHub.Contracts.Access;
using BuildingHub.Domain.Calendar;
using BuildingHub.Web.Client.Session;

namespace BuildingHub.Web.Client.Formatting;

/// <summary>
/// Business dates as the user reads them: Jalali <c>1404/07/01</c> by default or Gregorian <c>2025-09-23</c>
/// (R-0018 FR-4), always with Western digits (ADR 0019). Jalali conversion uses the official table only.
/// </summary>
public static class DateText
{
    public const string Missing = "—";

    private static bool Jalali => DisplayOptions.Current.Calendar == CalendarSystem.Jalali;

    public static string Format(DateOnly date) =>
        Jalali && SolarHijriCalendar.TryFromGregorian(date, out var solar)
            ? solar.ToString()
            : date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>A date, or a dash when there is none (an open end).</summary>
    public static string Format(DateOnly? date) => date is { } d ? Format(d) : Missing;

    /// <summary>The year alone, for timeline axes.</summary>
    public static string Year(DateOnly date) =>
        (Jalali && SolarHijriCalendar.TryFromGregorian(date, out var solar) ? solar.Year : date.Year).ToString(CultureInfo.InvariantCulture);

    /// <summary>A moment in the building's time zone, such as a code's expiry: date and 24-hour time.</summary>
    public static string Format(DateTimeOffset moment, string? timeZone)
    {
        var local = TryFindZone(timeZone, out var zone) ? TimeZoneInfo.ConvertTime(moment, zone) : moment.ToLocalTime();
        return Format(DateOnly.FromDateTime(local.DateTime)) + " " + local.ToString("HH:mm", CultureInfo.InvariantCulture);
    }

    /// <summary>Today in the building's time zone; business dates follow the building, not the device.</summary>
    public static DateOnly Today(string? timeZone)
    {
        var now = DateTimeOffset.UtcNow;
        return DateOnly.FromDateTime((TryFindZone(timeZone, out var zone) ? TimeZoneInfo.ConvertTime(now, zone) : now.ToLocalTime()).DateTime);
    }

    private static bool TryFindZone(string? id, [NotNullWhen(true)] out TimeZoneInfo? zone)
    {
        zone = null;
        if (string.IsNullOrEmpty(id))
        {
            return false;
        }

        try
        {
            zone = TimeZoneInfo.FindSystemTimeZoneById(id);
            return true;
        }
        catch (TimeZoneNotFoundException)
        {
            return false;
        }
        catch (InvalidTimeZoneException)
        {
            return false;
        }
    }
}
