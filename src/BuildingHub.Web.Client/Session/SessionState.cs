using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Building;
using BuildingHub.Web.Client.Api;

namespace BuildingHub.Web.Client.Session;

/// <summary>
/// The signed-in user and the building, read once at startup and again after signing in or out (the antiforgery token
/// changes with the identity). The one source of truth for roles and display options in the client (FE-08); the server
/// still checks every call.
/// </summary>
public sealed class SessionState(ApiClient api)
{
    public SessionResponse? Session { get; private set; }

    public BuildingResponse? Building { get; private set; }

    /// <summary>Why the session could not be read, or null.</summary>
    public ApiProblem? LoadProblem { get; private set; }

    public bool IsAuthenticated => Session?.IsAuthenticated == true;

    public IReadOnlyList<Role> Roles => Session?.Roles ?? [];

    public bool Has(Role role) => Roles.Contains(role);

    public bool HasAny(params Role[] roles) => roles.Any(Has);

    /// <summary>Reads the session and, for a fully signed-in user, the building.</summary>
    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        var session = await api.GetSessionAsync(cancellationToken);
        LoadProblem = session.Problem;
        Session = session.Value;
        Building = null;
        if (Session is { IsAuthenticated: true, TotpEnrolmentRequired: false, SetupRequired: false })
        {
            // The building name and defaults are nice to have; a failure here does not stop the page.
            Building = (await api.GetBuildingAsync(cancellationToken)).Value;
        }
    }

    /// <summary>Takes the building as saved by the settings page, so the top bar shows the new name.</summary>
    public void Update(BuildingResponse building) => Building = building;
}
