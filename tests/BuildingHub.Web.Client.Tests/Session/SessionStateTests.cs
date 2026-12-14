using BuildingHub.Contracts.Access;
using BuildingHub.Web.Client.Session;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingHub.Web.Client.Tests.Session;

/// <summary>Entering and leaving a building in the client (ADR 0020).</summary>
public sealed class SessionStateTests() : ClientTestContext("en")
{
    [Fact]
    public async Task Entering_a_building_adds_the_roles_there_and_leaving_drops_them()
    {
        await SignInAsync(1, Role.Administrator, Role.Manager);
        var session = Services.GetRequiredService<SessionState>();

        Assert.Equal([Role.Administrator, Role.Manager], session.Roles);
        Assert.Equal("sample-tower/people", session.Href("people"));

        session.Leave();

        Assert.Equal([Role.Administrator], session.Roles);
        Assert.Null(session.Route);
        Assert.Equal("people", session.Href("people"));
    }

    [Fact]
    public async Task Before_totp_enrolment_the_building_itself_is_not_read()
    {
        Api.Json("GET access/session", new SessionResponse(
                true, 1, "Sample User", [], [new SessionBuilding(1, SampleRoute, "Sample Tower", BuildingHub.Contracts.Tenancy.BuildingStatus.Active)], true, false, "csrf-token", null, false))
           .Json($"GET buildings/{SampleRoute}/access/session", new BuildingSessionResponse(SampleRoute, "Sample Tower", [Role.Auditor], BuildingHub.Contracts.Tenancy.BuildingStatus.Active, false));
        var session = Services.GetRequiredService<SessionState>();
        await session.LoadAsync(TestContext.Current.CancellationToken);

        Assert.True(await session.EnterAsync(SampleRoute, TestContext.Current.CancellationToken));

        Assert.Equal([Role.Auditor], session.Roles);
        Assert.DoesNotContain(Api.Requests, r => r.Path == $"buildings/{SampleRoute}");
    }
}
