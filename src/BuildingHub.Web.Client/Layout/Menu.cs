using BuildingHub.Contracts.Access;

namespace BuildingHub.Web.Client.Layout;

/// <summary>A link of the main menu: its address and the resource key of its text.</summary>
public sealed record MenuLink(string Href, string TextKey);

/// <summary>A titled group of the main menu.</summary>
public sealed record MenuGroup(string TitleKey, IReadOnlyList<MenuLink> Links);

/// <summary>
/// The main menu by role, as reviewed in the prototypes (owner's review, 2026-12-13): the administrator configures,
/// the manager and the auditor work with people and occupancy, owners and residents see their own apartments. The
/// server checks every call; the menu only leaves out what would be refused.
/// </summary>
public static class Menu
{
    public static IReadOnlyList<MenuGroup> For(IReadOnlyCollection<Role> roles)
    {
        ArgumentNullException.ThrowIfNull(roles);
        var groups = new List<MenuGroup>();
        if (roles.Contains(Role.Administrator))
        {
            groups.Add(new("MenuSystem", [new("users", "NavUsers"), new("apartments", "NavApartments"), new("settings", "NavSettings")]));
        }

        if (roles.Contains(Role.Manager) || roles.Contains(Role.Auditor) || roles.Contains(Role.PastManager))
        {
            groups.Add(new("MenuDailyWork", [new("people", "NavPeople"), new("occupancy", "NavOccupancy")]));
            if (!roles.Contains(Role.Administrator))
            {
                groups.Add(new("MenuBuilding", [new("apartments", "NavApartments")]));
            }
        }

        if (roles.Contains(Role.Owner) || roles.Contains(Role.Resident))
        {
            groups.Add(new("MenuMyHome", [new("my-home", "NavMyHome")]));
        }

        groups.Add(new("MenuMyAccount", [new("account", "NavAccount")]));
        return groups;
    }

    /// <summary>Where the start address leads: the first page of the user's menu.</summary>
    public static string Home(IReadOnlyCollection<Role> roles) => For(roles)[0].Links[0].Href;
}
