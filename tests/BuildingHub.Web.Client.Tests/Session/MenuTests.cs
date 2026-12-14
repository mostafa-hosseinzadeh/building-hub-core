using BuildingHub.Contracts.Access;
using BuildingHub.Web.Client.Layout;

namespace BuildingHub.Web.Client.Tests.Session;

/// <summary>The menu each role sees (prototypes/m1/index.html; R-0004 FR-1).</summary>
public sealed class MenuTests
{
    private static string[] Links(params Role[] roles) => [.. Menu.For(roles).SelectMany(g => g.Links).Select(l => l.Href)];

    [Fact]
    public void The_administrator_manages_users_apartments_and_settings() =>
        Assert.Equal(["users", "apartments", "settings", "account"], Links(Role.Administrator));

    [Fact]
    public void The_manager_works_with_people_and_occupancy_and_reads_apartments() =>
        Assert.Equal(["people", "occupancy", "apartments", "account"], Links(Role.Manager));

    [Fact]
    public void An_administrator_who_is_also_manager_sees_apartments_once()
    {
        var links = Links(Role.Administrator, Role.Manager);

        Assert.Single(links, l => l == "apartments");
        Assert.Contains("people", links);
    }

    [Fact]
    public void Owners_and_residents_see_their_home_first()
    {
        Assert.Equal(["my-home", "account"], Links(Role.Resident));
        Assert.Equal("my-home", Menu.Home([Role.Owner]));
    }

    [Fact]
    public void A_user_without_roles_has_only_their_account() => Assert.Equal(["account"], Links());
}
