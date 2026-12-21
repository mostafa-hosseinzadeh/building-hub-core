using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Rules;
using BuildingHub.Web.Client.Formatting;
using BuildingHub.Web.Client.Resources;
using Microsoft.Extensions.Localization;

namespace BuildingHub.Web.Client.Features.Rules;

/// <summary>How the pages of rules and decisions word settings, days and decisions.</summary>
public static class RulesText
{
    /// <summary>Who reads the decisions and every version of the rules (R-0006); all members read the rules in force.</summary>
    public static Role[] Readers { get; } = [Role.Manager, Role.Auditor, Role.Administrator];

    public static string Vacancy(RuleSettings settings, IStringLocalizer<Strings> text)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(text);
        return settings.Vacancy == VacancyTreatment.Percentage
            ? text["VacancyPays", NumberText.Format(settings.VacancyPercent)].Value
            : text["Vacancy." + settings.Vacancy].Value;
    }

    public static string Rounding(long unit, IStringLocalizer<Strings> text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return unit == 0 ? text["NoRounding"].Value : text["AmountInRials", MoneyText.Format(unit)].Value;
    }

    /// <summary>The days a version applies: from a day on, or from one to another.</summary>
    public static string Days(DateOnly from, DateOnly? to, IStringLocalizer<Strings> text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return to is { } last ? text["FromTo", DateText.Format(from), DateText.Format(last)].Value : text["FromDate", DateText.Format(from)].Value;
    }

    /// <summary>A decision in the drop-down of a form: its date, then its title.</summary>
    public static string Option(DecisionItem decision, IStringLocalizer<Strings> text)
    {
        ArgumentNullException.ThrowIfNull(decision);
        ArgumentNullException.ThrowIfNull(text);
        return DateText.Format(decision.DecisionDate) + text["ListSeparator"] + decision.Title;
    }
}
