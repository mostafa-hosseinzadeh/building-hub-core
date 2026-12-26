using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Building;
using BuildingHub.Web.Client.Api;

namespace BuildingHub.Web.Client.Session;

/// <summary>
/// The signed-in user, the buildings they belong to and the building they work in, read at startup and again after
/// signing in or out (the antiforgery token changes with the identity). The one source of truth for roles and display
/// options in the client (FE-08); the server still checks every call. Pages of one building live under its route
/// (<c>/{route}/...</c>, ADR 0020); the layout enters the building of the address before such a page loads.
/// </summary>
public sealed class SessionState(ApiClient api)
{
    public SessionResponse? Session { get; private set; }

    /// <summary>The building entered, or null.</summary>
    public BuildingResponse? Building { get; private set; }

    /// <summary>The blocks of the building entered, in order; empty while it has one, and then no page mentions blocks
    /// (R-0028 FR-2).</summary>
    public IReadOnlyList<BlockReference> Blocks => Building?.Blocks ?? [];

    /// <summary>Raised when the blocks changed, so the menu shows or hides their page.</summary>
    public event Action? BlocksChanged;

    /// <summary>The user in the building entered: its route, name and the user's roles there.</summary>
    public BuildingSessionResponse? BuildingSession { get; private set; }

    /// <summary>The largest file the entered building's records take, in bytes (R-0017 FR-1).</summary>
    public long MaxFileSize => BuildingSession?.MaxFileSize ?? BuildingHub.Contracts.Files.FileLimits.DefaultMaxSize;

    /// <summary>Why the session could not be read, or null.</summary>
    public ApiProblem? LoadProblem { get; private set; }

    public bool IsAuthenticated => Session?.IsAuthenticated == true;

    /// <summary>The buildings the user belongs to that have a route, so their pages can be reached.</summary>
    public IReadOnlyList<RoutedBuilding> Buildings =>
        [.. (Session?.Buildings ?? []).Where(b => b.Route is not null).Select(b => new RoutedBuilding(b.Route!, b.Name, b.Status))];

    /// <summary>The user's buildings without a route yet, whose manager sets it once (R-0023 FR-3).</summary>
    public IReadOnlyList<SessionBuilding> Unrouted => [.. (Session?.Buildings ?? []).Where(b => b.Route is null)];

    /// <summary>True when the building entered refuses every change: archived, or read by the administrator without a
    /// role in it (R-0023 FR-5, FR-10).</summary>
    public bool ReadOnly => BuildingSession?.ReadOnly == true;

    /// <summary>True when the building's subscription is unpaid after its grace period: every change is refused with
    /// <c>billing.subscription_inactive</c>, except the manager's subscription claims and tickets (R-0026 FR-8).</summary>
    public bool Unpaid => BuildingSession?.Subscription?.State == BuildingHub.Contracts.Billing.SubscriptionState.Unpaid;

    /// <summary>Whether the user may change things with this role: they hold it, and the building is neither read-only
    /// nor unpaid.</summary>
    public bool CanChange(Role role) => Has(role) && !ReadOnly && !Unpaid;

    /// <summary>False while the entered building's opening balances are a draft: the pages that record money say so and
    /// record nothing (R-0032 FR-7, AC-6).</summary>
    public bool BooksStarted => Building?.IsLive != false;

    /// <summary>Whether the user may take the actions an unpaid building still allows with this role: subscription
    /// claims and tickets (R-0026 FR-8, AC-2).</summary>
    public bool CanChangeWhenUnpaid(Role role) => Has(role) && !ReadOnly;

    /// <summary>Whether the user may open this route: one of their buildings, or any building for the administrator,
    /// who reads every building (R-0023 FR-5). The server answers "not found" for anything else.</summary>
    public bool CanOpen(string route) => FindBuilding(route) is not null || (Session?.Roles ?? []).Contains(Role.Administrator);

    /// <summary>The route of the building entered, or null.</summary>
    public string? Route => BuildingSession?.Route;

    /// <summary>The platform roles and the roles in the building entered.</summary>
    public IReadOnlyList<Role> Roles => [.. (Session?.Roles ?? []).Concat(BuildingSession?.Roles ?? []).Distinct()];

    public bool Has(Role role) => Roles.Contains(role);

    public bool HasAny(params Role[] roles) => roles.Any(Has);

    /// <summary>The address of a page of the building entered.</summary>
    public string Href(string path) => Route is null ? path : $"{Route}/{path}";

    /// <summary>The user's building with this route (case ignored), or null.</summary>
    public RoutedBuilding? FindBuilding(string route) =>
        Buildings.FirstOrDefault(b => string.Equals(b.Route, route, StringComparison.OrdinalIgnoreCase));

    /// <summary>Reads the session. A building entered before stays entered while the user still belongs to it.</summary>
    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        var session = await api.GetSessionAsync(cancellationToken);
        LoadProblem = session.Problem;
        Session = session.Value;
        var route = Route;
        Leave();
        if (route is not null && CanOpen(route))
        {
            await EnterAsync(route, cancellationToken);
        }
    }

    /// <summary>Enters one of the user's buildings: reads the user's roles there and the building. False when the
    /// building could not be read; <see cref="LoadProblem"/> says why, unless the building was not found.</summary>
    public async Task<bool> EnterAsync(string route, CancellationToken cancellationToken = default)
    {
        if (string.Equals(Route, route, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        Leave();
        api.BuildingRoute = route.ToLowerInvariant();
        var session = await api.GetBuildingSessionAsync(cancellationToken);
        if (!session.IsSuccess)
        {
            api.BuildingRoute = null;
            // A building the user no longer belongs to reads as not found; other failures show with a retry.
            LoadProblem = session.Problem?.Status == 404 ? null : session.Problem;
            return false;
        }

        BuildingSession = session.Value;
        // The building's defaults are nice to have; a failure here does not stop the page. Before TOTP enrolment the
        // building cannot be read yet.
        Building = Session?.TotpEnrolmentRequired == true ? null : (await api.GetBuildingAsync(cancellationToken)).Value;
        return true;
    }

    /// <summary>Takes the building as saved by the settings page, so the top bar shows the new name.</summary>
    public void Update(BuildingResponse building) => Building = building;

    /// <summary>Takes the blocks as a change of them answered.</summary>
    public void UpdateBlocks(IReadOnlyList<BlockItem> blocks)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        Building = Building is { } building ? building with { Blocks = [.. blocks.Select(b => new BlockReference(b.Id, b.Name))] } : null;
        BlocksChanged?.Invoke();
    }

    /// <summary>Leaves the building entered; the user keeps the platform roles.</summary>
    public void Leave()
    {
        api.BuildingRoute = null;
        BuildingSession = null;
        Building = null;
    }
}

/// <summary>A building of the user that has a route.</summary>
public sealed record RoutedBuilding(string Route, string Name, BuildingHub.Contracts.Tenancy.BuildingStatus Status);
