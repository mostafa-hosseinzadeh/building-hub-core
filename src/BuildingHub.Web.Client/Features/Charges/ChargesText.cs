using System.Globalization;
using System.Text.RegularExpressions;
using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Charges;
using BuildingHub.Contracts.Rules;
using BuildingHub.Domain.Calendar;
using BuildingHub.Web.Client.Features.Rules;
using BuildingHub.Web.Client.Formatting;
using BuildingHub.Web.Client.Resources;
using Microsoft.Extensions.Localization;

namespace BuildingHub.Web.Client.Features.Charges;

/// <summary>How the pages of charges word periods, lines and the way a share was worked out (R-0008 FR-8).</summary>
public static partial class ChargesText
{
    /// <summary>A period: the name of its Solar Hijri month, or its first and last day.</summary>
    public static string Period(DateOnly from, DateOnly to, IStringLocalizer<Strings> text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return SolarHijriCalendar.TryFromGregorian(from, out var first) && SolarHijriCalendar.MonthOf(from) == (from, to)
            ? text[$"Month{first.Month}"].Value + " " + first.Year.ToString(CultureInfo.InvariantCulture)
            : text["FromTo", DateText.Format(from), DateText.Format(to)].Value;
    }

    /// <summary>A key that sorts apartments as people count them: 2 before 10, and A-2 before B-1.</summary>
    public static string ApartmentOrder(string label) => Digits().Replace(label, m => m.Value.PadLeft(9, '0'));

    /// <summary>Whom a charge is for, in a building with several blocks.</summary>
    public static string Scope(bool wholeBuilding, IReadOnlyList<BlockReference> blocks, IStringLocalizer<Strings> text)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        ArgumentNullException.ThrowIfNull(text);
        var parts = blocks.Select(b => text["BlockN", b.Name].Value);
        return string.Join(text["ListSeparator"], wholeBuilding ? parts.Prepend(text["WholeBuilding"].Value) : parts);
    }

    /// <summary>The amount of a line: the total, the amount of each apartment, or the sum of a manual list.</summary>
    public static string Amount(ChargeLineDraft line, IStringLocalizer<Strings> text)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(text);
        return text[line.Split == SplitMethod.Fixed ? "RialsPerApartment" : "AmountInRials", MoneyText.Format(line.Total)].Value;
    }

    /// <summary>The settings of a line in one row: how it is split, what vacant apartments pay, and the rest where it is not
    /// the usual.</summary>
    public static string Settings(RuleSettings settings, IStringLocalizer<Strings> text)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(text);
        List<string> parts = [text["Split." + settings.SplitMethod].Value];
        if (settings.SplitMethod != SplitMethod.ManualList)
        {
            parts.Add(text["VacantPay." + settings.Vacancy, NumberText.Format(settings.VacancyPercent)].Value);
        }

        parts.Add(text["ProrationShort." + settings.Proration].Value);
        if (settings.RoundingUnit > 0)
        {
            parts.Add(text["RoundedTo", RulesText.Rounding(settings.RoundingUnit, text)].Value);
        }

        if (settings.BufferPercent > 0)
        {
            parts.Add(text["BufferOf", NumberText.Format(settings.BufferPercent)].Value);
        }

        return string.Join(" · ", parts);
    }

    /// <summary>Why a tenure owes its share: the value it was worked out from, its days, a vacancy and the rounding.</summary>
    public static string How(ChargeShare share, ChargeLineShares line, long? amount, DateOnly from, DateOnly to, IStringLocalizer<Strings> text)
    {
        ArgumentNullException.ThrowIfNull(share);
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(text);
        // Only the last day counts when everything goes to whoever is there at the end of the period.
        var byDays = line.Settings.Proration == Proration.DayBased;
        var allDays = byDays ? to.DayNumber - from.DayNumber + 1 : 1;
        var days = share.Days.Sum(Length);
        var whole = NumberText.Format(line.TotalWeight / allDays);
        var parts = new List<string>();
        switch (line.Settings.SplitMethod)
        {
            case SplitMethod.Fixed:
                parts.Add(text["RialsPerApartment", MoneyText.Format(amount ?? 0)].Value);
                break;
            case SplitMethod.ManualList:
                parts.Add(text["HowListed"].Value);
                break;
            case SplitMethod.Equal:
                parts.Add(text["HowEqual", whole].Value);
                break;
            case SplitMethod.Residents when byDays:
                parts.Add(string.Join(" + ", share.Days.Select(d => text["ResidentsTimesDays", NumberText.Format(d.Value), Length(d)].Value)));
                parts.Add(text["ResidentDaysOf", NumberText.Format(share.Weight), NumberText.Format(line.TotalWeight)].Value);
                break;
            default:
                parts.Add(text["How." + line.Settings.SplitMethod, string.Join(text["ListSeparator"], share.Days.Select(d => NumberText.Format(d.Value)).Distinct()), whole].Value);
                break;
        }

        if (days < allDays && line.Settings.SplitMethod != SplitMethod.Residents)
        {
            parts.Add(text["DaysOf", days, allDays].Value);
        }

        if (line.Settings.Vacancy == VacancyTreatment.Percentage && line.Settings.SplitMethod != SplitMethod.ManualList && share.Days.Any(d => d.IsVacant))
        {
            parts.Add(text["HowVacant", NumberText.Format(line.Settings.VacancyPercent)].Value);
        }

        if (share.Rounding > 0)
        {
            parts.Add(text["RoundedUpBy", MoneyText.Format(share.Rounding)].Value);
        }

        return string.Join(text["PartSeparator"], parts);

        static int Length(ShareDays days) => days.To.DayNumber - days.From.DayNumber + 1;
    }

    /// <summary>What keeps a charge from being issued: the line, the apartment and the days, then why.</summary>
    public static string Problem(ChargeProblem problem, IReadOnlyList<ChargeLineDraft> lines, IStringLocalizer<Strings> text)
    {
        ArgumentNullException.ThrowIfNull(problem);
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(text);
        var where = new List<string>();
        if (problem.Line is { } index && index < lines.Count)
        {
            where.Add(lines[index].Name);
        }

        if (problem.Apartment is not null)
        {
            where.Add(text["ApartmentTitle", "\u2068" + problem.Apartment + "\u2069"].Value);
        }

        if (problem.From is { } from && problem.To is { } to)
        {
            where.Add(text["FromTo", DateText.Format(from), DateText.Format(to)].Value);
        }

        var known = text["Error." + problem.Code];
        var why = known.ResourceNotFound ? text["Error.Unexpected"].Value : known.Value;
        return where.Count == 0 ? why : string.Join(text["ListSeparator"], where) + ": " + why;
    }

    [GeneratedRegex("[0-9]+")]
    private static partial Regex Digits();
}
