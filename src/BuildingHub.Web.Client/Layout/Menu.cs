using BuildingHub.Contracts.Access;

namespace BuildingHub.Web.Client.Layout;

/// <summary>A link of the main menu: its address, the resource key of its text, and the count it shows, if any.</summary>
public sealed record MenuLink(string Href, string TextKey, MenuBadge Badge = MenuBadge.None);

/// <summary>Which support count a menu link shows (R-0024 FR-7).</summary>
public enum MenuBadge
{
    None,
    Tickets,
    Feedback,
    TicketDesk,
    FeedbackDesk,
}

/// <summary>A titled group of the main menu.</summary>
public sealed record MenuGroup(string TitleKey, IReadOnlyList<MenuLink> Links);

/// <summary>
/// The main menu by role, as reviewed in the prototypes (owner's review, 2026-12-13; ADR 0020): the administrator runs
/// the platform (its buildings, accounts and settings) and reads any building it enters, as the auditor does (R-0023
/// FR-5); in the building entered, the manager configures it and works with people, occupancy and the ledger, the auditor reads,
/// owners and residents see their own apartments and the rules in force. Pages of a building are under its route. The server checks every
/// call; the menu only leaves out what would be refused. The page of blocks is there only in a building with several
/// (R-0028 FR-2).
/// </summary>
public static class Menu
{
    /// <summary>The feedback page; the menu adds the page the user came from (R-0024 FR-5).</summary>
    public const string FeedbackHref = "account/feedback";

    public static IReadOnlyList<MenuGroup> For(IReadOnlyCollection<Role> roles, string? route, bool hasBlocks = false)
    {
        ArgumentNullException.ThrowIfNull(roles);
        string In(string path) => $"{route}/{path}";
        var groups = new List<MenuGroup>();
        if (route is not null && (roles.Contains(Role.Manager) || roles.Contains(Role.Auditor) || roles.Contains(Role.PastManager) || roles.Contains(Role.Administrator)))
        {
            groups.Add(new("MenuDailyWork", [new(In("people"), "NavPeople"), new(In("occupancy"), "NavOccupancy")]));
            var reads = roles.Contains(Role.Manager) || roles.Contains(Role.Auditor) || roles.Contains(Role.Administrator);
            var spending = new List<MenuLink> { new(In("manager-account"), "NavManagerAccount") };
            var accounting = new List<MenuLink> { new(In("journal"), "NavJournal"), new(In("accounts"), "NavAccounts"), new(In("fiscal-years"), "NavFiscalYears") };
            if (reads)
            {
                // A past manager reads only what the building owes them (R-0027 FR-6).
                spending.InsertRange(0, [new(In("charges"), "NavCharges"), new(In("charges/recurring"), "NavRecurringCharges"), new(In("expenses"), "NavExpenses"), new(In("income"), "NavIncome"), new(In("money"), "NavMoney")]);
                spending.Add(new(In("providers"), "NavProviders"));
                accounting.InsertRange(0, [new(In("opening-balances"), "NavStartOfBooks"), new(In("cost-categories"), "NavCostCategories")]);
            }

            groups.Add(new("MenuSpending", spending));
            groups.Add(new("MenuAccounting", accounting));
            // Tickets are the active manager's (R-0024 FR-1); the administrator answers them on the platform's desk.
            var building = new List<MenuLink> { new(In("apartments"), "NavApartments"), new(In("rules-in-force"), "NavRulesInForce") };
            if (reads)
            {
                if (hasBlocks)
                {
                    building.Insert(1, new(In("blocks"), "NavBlocks"));
                }

                // Past managers read the rules as members do (R-0006 FR-6).
                building.AddRange([new(In("rules"), "NavRules"), new(In("decisions"), "NavDecisions")]);
            }

            if (roles.Contains(Role.Manager))
            {
                building.AddRange([new(In("settings"), "NavSettings"), new(In("subscription"), "NavSubscription"), new(In("support"), "NavSupport", MenuBadge.Tickets)]);
            }

            groups.Add(new("MenuBuilding", building));
        }

        if (route is not null && (roles.Contains(Role.Owner) || roles.Contains(Role.Resident)))
        {
            groups.Add(new("MenuMyHome", [new(In("my-home"), "NavMyHome")]));
            if (!groups.Exists(g => g.TitleKey == "MenuBuilding"))
            {
                groups.Add(new("MenuBuilding", [new(In("rules-in-force"), "NavRulesInForce")]));
            }
        }

        if (roles.Contains(Role.Administrator))
        {
            groups.Add(new("MenuSystem",
            [
                new("platform/buildings", "NavPlatformBuildings"), new("platform/tickets", "NavTicketDesk", MenuBadge.TicketDesk),
                new("platform/feedback", "NavFeedbackDesk", MenuBadge.FeedbackDesk), new("platform/billing", "NavBilling"), new("users", "NavUsers"), new("users/merges", "PersonMergesTitle"),
                new("platform/settings", "NavPlatformSettings"),
            ]));
        }

        // Invitations go to verified persons; the administrator is invited to no building (R-0023 FR-2, FR-7). Feedback
        // goes to the administrator from every other user (R-0024 FR-5).
        groups.Add(new("MenuMyAccount", roles.Contains(Role.Administrator)
            ? [new("account", "NavAccount")]
            : [new("account", "NavAccount"), new("account/invitations", "InvitationsTitle"), new(FeedbackHref, "NavFeedback", MenuBadge.Feedback)]));
        return groups;
    }

    /// <summary>Where a start address leads: the first page of the user's menu.</summary>
    public static string Home(IReadOnlyCollection<Role> roles, string? route) => For(roles, route)[0].Links[0].Href;
}
