using BuildingHub.Contracts.People;
using BuildingHub.Web.Client.Resources;
using Microsoft.Extensions.Localization;

namespace BuildingHub.Web.Client.Formatting;

/// <summary>
/// How a tenure is named on pages and statements: its contact or co-owners when known, otherwise its role and
/// apartment, such as "Resident of apartment 5" (R-0002 AC-4). Residents are not listed by name (NFR-1).
/// </summary>
public static class TenureTitle
{
    public static string Format(TenureSummary tenure, IStringLocalizer<Strings> text)
    {
        ArgumentNullException.ThrowIfNull(tenure);
        ArgumentNullException.ThrowIfNull(text);
        var names = tenure.Kind == TenureKind.Residency
            ? (tenure.ContactPersonName is { } contact ? [contact] : [])
            : tenure.CoOwners.Select(c => c.DisplayName).ToList();
        if (names.Count > 0)
        {
            return string.Join(text["NameSeparator"].Value, names);
        }

        var role = tenure.Kind == TenureKind.Residency ? "ResidentOfApartment" : "OwnerOfApartment";
        return text[role, UiLanguage.Digits(tenure.ApartmentNumber)].Value;
    }
}
