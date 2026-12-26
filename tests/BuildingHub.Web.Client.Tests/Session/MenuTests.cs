using BuildingHub.Contracts.Access;
using BuildingHub.Web.Client.Layout;

namespace BuildingHub.Web.Client.Tests.Session;

/// <summary>The menu each role sees (prototypes/m1/index.html; R-0004 FR-1; ADR 0020).</summary>
public sealed class MenuTests
{
    private const string Route = "sample-tower";

    private static string[] Links(string? route, params Role[] roles) => [.. Menu.For(roles, route).SelectMany(g => g.Links).Select(l => l.Href)];

    [Fact]
    public void The_administrator_manages_the_platform() =>
        Assert.Equal(["platform/buildings", "platform/tickets", "platform/feedback", "platform/billing", "users", "users/merges", "platform/settings", "account"], Links(null, Role.Administrator));

    [Fact]
    public void The_administrator_reads_the_building_entered_without_its_settings() =>
        Assert.Equal(
            ["sample-tower/people", "sample-tower/occupancy", "sample-tower/charges", "sample-tower/charges/recurring", "sample-tower/expenses", "sample-tower/income", "sample-tower/money", "sample-tower/manager-account", "sample-tower/providers", "sample-tower/opening-balances", "sample-tower/cost-categories", "sample-tower/journal", "sample-tower/accounts", "sample-tower/fiscal-years", "sample-tower/apartments", "sample-tower/rules-in-force", "sample-tower/rules", "sample-tower/decisions", "platform/buildings", "platform/tickets", "platform/feedback", "platform/billing", "users", "users/merges", "platform/settings", "account"],
            Links(Route, Role.Administrator));

    [Fact]
    public void The_manager_works_with_people_and_configures_the_building_under_its_route() =>
        Assert.Equal(
            ["sample-tower/people", "sample-tower/occupancy", "sample-tower/charges", "sample-tower/charges/recurring", "sample-tower/expenses", "sample-tower/income", "sample-tower/money", "sample-tower/manager-account", "sample-tower/providers", "sample-tower/opening-balances", "sample-tower/cost-categories", "sample-tower/journal", "sample-tower/accounts", "sample-tower/fiscal-years", "sample-tower/apartments", "sample-tower/rules-in-force", "sample-tower/rules", "sample-tower/decisions", "sample-tower/settings", "sample-tower/subscription", "sample-tower/support", "account", "account/invitations", "account/feedback"],
            Links(Route, Role.Manager));

    [Fact]
    public void The_auditor_reads_but_has_no_settings() =>
        Assert.Equal(["sample-tower/people", "sample-tower/occupancy", "sample-tower/charges", "sample-tower/charges/recurring", "sample-tower/expenses", "sample-tower/income", "sample-tower/money", "sample-tower/manager-account", "sample-tower/providers", "sample-tower/opening-balances", "sample-tower/cost-categories", "sample-tower/journal", "sample-tower/accounts", "sample-tower/fiscal-years", "sample-tower/apartments", "sample-tower/rules-in-force", "sample-tower/rules", "sample-tower/decisions", "account", "account/invitations", "account/feedback"], Links(Route, Role.Auditor));

    [Theory]
    [Trait("AC", "R-0028.AC-1")]
    [InlineData(Role.Manager, true)]
    [InlineData(Role.Auditor, true)]
    [InlineData(Role.Administrator, true)]
    [InlineData(Role.PastManager, false)]
    [InlineData(Role.Owner, false)]
    public void Blocks_are_in_the_menu_only_in_a_divided_building(Role role, bool shown)
    {
        string[] With(bool hasBlocks) => [.. Menu.For([role], Route, hasBlocks).SelectMany(g => g.Links).Select(l => l.Href)];

        Assert.DoesNotContain("sample-tower/blocks", With(false));
        Assert.Equal(shown, With(true).Contains("sample-tower/blocks"));
    }

    [Fact]
    public void A_past_manager_reads_the_ledger_and_the_rules_in_force_but_no_decisions()
    {
        var links = Links(Route, Role.PastManager, Role.Owner);

        Assert.Contains("sample-tower/journal", links);
        Assert.DoesNotContain("sample-tower/decisions", links);
        Assert.DoesNotContain("sample-tower/rules", links);
        Assert.Single(links, l => l == "sample-tower/rules-in-force");
        Assert.Contains("sample-tower/manager-account", links);
        Assert.DoesNotContain("sample-tower/expenses", links);
        Assert.DoesNotContain("sample-tower/charges", links);
        Assert.DoesNotContain("sample-tower/providers", links);
    }

    [Fact]
    public void An_administrator_who_is_also_manager_sees_both()
    {
        var links = Links(Route, Role.Administrator, Role.Manager);

        Assert.Contains("users", links);
        Assert.Contains("sample-tower/settings", links);
        Assert.Equal("sample-tower/people", Menu.Home([Role.Administrator, Role.Manager], Route));
    }

    [Fact]
    public void Owners_and_residents_see_their_home_first()
    {
        Assert.Equal(["sample-tower/my-home", "sample-tower/rules-in-force", "account", "account/invitations", "account/feedback"], Links(Route, Role.Resident));
        Assert.Equal("sample-tower/my-home", Menu.Home([Role.Owner], Route));
    }

    [Fact]
    public void Building_links_need_a_building() => Assert.Equal(["account", "account/invitations", "account/feedback"], Links(null, Role.Manager));

    [Fact]
    public void A_user_without_roles_has_only_their_account_invitations_and_feedback() => Assert.Equal(["account", "account/invitations", "account/feedback"], Links(Route));
}
