using BuildingHub.Contracts.Access;

namespace BuildingHub.Web.Client.Layout;

/// <summary>A link of the main menu: its address and the resource key of its text.</summary>
public sealed record MenuLink(string Href, string TextKey);

/// <summary>A titled group of the main menu.</summary>
public sealed record MenuGroup(string TitleKey, IReadOnlyList<MenuLink> Links);

/// <summary>
/// The main menu by role, as reviewed in the prototypes (owner's review, 2026-12-13; ADR 0020): the administrator runs
/// the platform (its buildings, accounts and settings) and reads any building it enters, as the auditor does (R-0023
/// FR-5); in the building entered, the manager configures it and works with people and occupancy, the auditor reads,
/// owners and residents see their own apartments. Pages of a building are under its route. The server checks every
/// call; the menu only leaves out what would be refused.
/// </summary>
public static class Menu
{
    public static IReadOnlyList<MenuGroup> For(IReadOnlyCollection<Role> roles, string? route)
    {
        ArgumentNullException.ThrowIfNull(roles);
        string In(string path) => $"{route}/{path}";
        var groups = new List<MenuGroup>();
        if (route is not null && (roles.Contains(Role.Manager) || roles.Contains(Role.Auditor) || roles.Contains(Role.PastManager) || roles.Contains(Role.Administrator)))
        {
            groups.Add(new("MenuDailyWork", [new(In("people"), "NavPeople"), new(In("occupancy"), "NavOccupancy")]));
            groups.Add(new("MenuBuilding", roles.Contains(Role.Manager)
                ? [new(In("apartments"), "NavApartments"), new(In("settings"), "NavSettings")]
                : [new(In("apartments"), "NavApartments")]));
        }

        if (route is not null && (roles.Contains(Role.Owner) || roles.Contains(Role.Resident)))
        {
            groups.Add(new("MenuMyHome", [new(In("my-home"), "NavMyHome")]));
        }

        if (roles.Contains(Role.Administrator))
        {
            groups.Add(new("MenuSystem",
            [
                new("platform/buildings", "NavPlatformBuildings"), new("users", "NavUsers"), new("users/merges", "PersonMergesTitle"),
                new("platform/settings", "NavPlatformSettings"),
            ]));
        }

        // Invitations go to verified persons; the administrator is invited to no building (R-0023 FR-2, FR-7).
        groups.Add(new("MenuMyAccount", roles.Contains(Role.Administrator)
            ? [new("account", "NavAccount")]
            : [new("account", "NavAccount"), new("account/invitations", "InvitationsTitle")]));
        return groups;
    }

    /// <summary>Where a start address leads: the first page of the user's menu.</summary>
    public static string Home(IReadOnlyCollection<Role> roles, string? route) => For(roles, route)[0].Links[0].Href;
}
