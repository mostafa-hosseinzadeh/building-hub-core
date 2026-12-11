using System.Globalization;
using BuildingHub.Domain.Calendar;

namespace BuildingHub.Domain.Tests.Calendar;

/// <summary>
/// Notices when a .NET runtime changes System.Globalization.PersianCalendar. The official table stays the source of truth
/// (ADR 0009); on failure, re-run build/tools/CompareDotNetPersianCalendar.cs, commit its result and review the difference.
/// This is one of the two places allowed to use PersianCalendar.
/// </summary>
public sealed class DotNetPersianCalendarComparisonTests
{
    [Fact]
    public void DotNet_PersianCalendar_agrees_with_the_official_table_in_every_year()
    {
        var dotNet = new PersianCalendar();
        var differences = new List<string>();

        for (var year = SolarHijriCalendar.MinYear; year <= SolarHijriCalendar.MaxYear; year++)
        {
            var dotNetFirstDay = DateOnly.FromDateTime(dotNet.ToDateTime(year, 1, 1, 0, 0, 0, 0));
            if (dotNetFirstDay != SolarHijriCalendar.FirstDayOfYear(year))
            {
                differences.Add($"{year}: first day {dotNetFirstDay:yyyy-MM-dd}, table {SolarHijriCalendar.FirstDayOfYear(year):yyyy-MM-dd}");
            }

            if (dotNet.IsLeapYear(year) != SolarHijriCalendar.IsLeapYear(year))
            {
                differences.Add($"{year}: leap {dotNet.IsLeapYear(year)}, table {SolarHijriCalendar.IsLeapYear(year)}");
            }
        }

        Assert.True(differences.Count == 0, $"Runtime {Environment.Version}: " + string.Join("; ", differences));
    }

    [Fact]
    public void Committed_comparison_result_shows_no_differences()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Calendar", "DotNetPersianCalendarComparison.csv");
        var rows = File.ReadAllLines(path).Skip(1).Where(l => l.Length > 0).Select(l => l.Split(',')).ToList();

        Assert.Equal(293, rows.Count);
        Assert.All(rows, r => Assert.True(r[3] == "True" && r[6] == "True", $"Year {r[0]} differs in the committed comparison."));
    }
}
