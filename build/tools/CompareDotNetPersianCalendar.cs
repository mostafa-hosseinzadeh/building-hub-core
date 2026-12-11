#:property PublishAot=false
// Compares System.Globalization.PersianCalendar with the official Solar Hijri table
// (src/BuildingHub.Domain/Calendar/SolarHijriYears.csv) for every year in the table.
// The result is kept in the repository as evidence for ADR 0009, so it is re-run
// whenever the .NET runtime is upgraded.
//
// Usage (from the repository root):
//   dotnet run build/tools/CompareDotNetPersianCalendar.cs -- \
//     src/BuildingHub.Domain/Calendar/SolarHijriYears.csv \
//     src/BuildingHub.Domain/Calendar/DotNetPersianCalendarComparison.csv
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

if (args.Length != 2)
{
    Console.Error.WriteLine("Usage: CompareDotNetPersianCalendar.cs <SolarHijriYears.csv> <output.csv>");
    return 2;
}

var calendar = new PersianCalendar();
var lines = File.ReadAllLines(args[0]).Skip(1).Where(l => l.Length > 0).ToList();
var output = new StringBuilder();
output.AppendLine("Year,OfficialFirstDay,DotNetFirstDay,FirstDayMatches,OfficialLeap,DotNetLeap,LeapMatches");

var firstDayMismatches = new List<int>();
var leapMismatches = new List<int>();

foreach (var line in lines)
{
    var parts = line.Split(',');
    var year = int.Parse(parts[0], CultureInfo.InvariantCulture);
    var officialLeap = parts[1].Length > 0;
    var officialFirstDay = DateOnly.ParseExact(parts[2], "yyyy-MM-dd", CultureInfo.InvariantCulture);

    var dotNetFirstDay = DateOnly.FromDateTime(calendar.ToDateTime(year, 1, 1, 0, 0, 0, 0));
    var dotNetLeap = calendar.IsLeapYear(year);

    var firstDayMatches = dotNetFirstDay == officialFirstDay;
    var leapMatches = dotNetLeap == officialLeap;
    if (!firstDayMatches)
    {
        firstDayMismatches.Add(year);
    }

    if (!leapMatches)
    {
        leapMismatches.Add(year);
    }

    output.Append(CultureInfo.InvariantCulture,
        $"{year},{officialFirstDay:yyyy-MM-dd},{dotNetFirstDay:yyyy-MM-dd},{firstDayMatches},{officialLeap},{dotNetLeap},{leapMatches}\n");
}

File.WriteAllText(args[1], output.ToString());

Console.WriteLine($"Runtime: {RuntimeInformation.FrameworkDescription}");
Console.WriteLine($"Years compared: {lines.Count}");
Console.WriteLine($"1 Farvardin mismatches: {firstDayMismatches.Count} {string.Join(' ', firstDayMismatches)}");
Console.WriteLine($"Leap-year mismatches: {leapMismatches.Count} {string.Join(' ', leapMismatches)}");
return 0;
