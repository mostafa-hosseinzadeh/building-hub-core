using System.Text.RegularExpressions;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Files;

namespace BuildingHub.Domain.Tenancy;

/// <summary>Where a building is in its life (R-0023 FR-9, FR-10). Trial and subscription states join in step T.5.</summary>
public enum TenantStatus
{
    /// <summary>Members work in it as their roles allow.</summary>
    Active,

    /// <summary>Read-only for its members until <see cref="Tenant.ReadOnlyUntil"/>, then closed to them until the
    /// administrator reactivates it; nothing is deleted.</summary>
    Suspended,

    /// <summary>Read-only for its members until <see cref="Tenant.DeleteAfter"/>, when it is deleted.</summary>
    Archived,
}

/// <summary>
/// One building of the installation, as the platform sees it (ADR 0020): its route and status. The building's own
/// data, its settings included, lives in tables that carry this tenant's id. Central: has no tenant itself.
/// </summary>
public sealed partial class Tenant : TrackedEntity
{
    public const int RouteMinLength = 3;
    public const int RouteMaxLength = 40;
    public const int ReasonMaxLength = 500;

    /// <summary>How long a suspended building stays readable for its members, unless the administrator sets another
    /// period for it (R-0023 FR-10).</summary>
    public const int DefaultReadOnlyDays = 30;

    public const int MaxReadOnlyDays = 365;

    /// <summary>The bounds of a building's own file limit, in kilobytes (R-0017 FR-1).</summary>
    public const int MinFileKilobytes = 100;
    public const int MaxFileKilobytesLimit = StoredFile.MaxSize / 1024;

    /// <summary>The retention periods the administrator chooses from when archiving (R-0023 FR-10); 1 year by default.</summary>
    public static readonly IReadOnlyList<int> RetentionYears = [1, 2, 5];

    /// <summary>Words the client and the API use themselves, so no building may take them (R-0023 FR-3): the API and
    /// health paths, the folders of the client's files, the client's pages outside any building (its
    /// <c>ClientRoutes</c>) and a few kept for later.</summary>
    public static readonly IReadOnlySet<string> ReservedRoutes = new HashSet<string>(StringComparer.Ordinal)
    {
        "api", "health", "css", "fonts", "js", "assets",
        "setup", "login", "account", "users", "forgot-password", "reset-password", "redeem-code",
        "admin", "buildings", "platform", "help", "docs", "verify", "link",
    };

    private Tenant()
    {
    }

    /// <summary>Lower case; unique across buildings (R-0023 FR-3). Null until the manager sets it.</summary>
    public string? Route { get; private set; }

    public TenantStatus Status { get; private set; }

    /// <summary>Why the administrator suspended the building, shown to its members; null unless suspended.</summary>
    public string? StatusReason { get; private set; }

    /// <summary>When the building was suspended; null unless suspended.</summary>
    public DateTimeOffset? SuspendedAt { get; private set; }

    /// <summary>Until when a suspended building stays read-only for its members; from then on it is closed to them
    /// (R-0023 FR-10). Null unless suspended.</summary>
    public DateTimeOffset? ReadOnlyUntil { get; private set; }

    public DateTimeOffset? ArchivedAt { get; private set; }

    /// <summary>When an archived building is deleted (R-0023 FR-10); null unless archived.</summary>
    public DateTimeOffset? DeleteAfter { get; private set; }

    /// <summary>The building's own limit on the size of a file, set by the administrator; null for the default (R-0017
    /// FR-1).</summary>
    public int? MaxFileKilobytes { get; private set; }

    /// <summary>The largest stored file of a building with this limit, in bytes.</summary>
    public static long MaxFileSizeOf(int? maxFileKilobytes) => maxFileKilobytes is { } own ? own * 1024L : StoredFile.DefaultMaxSize;

    /// <summary>Members may read but not change anything (R-0023 FR-10): archived, or suspended and still in its
    /// read-only period.</summary>
    public bool IsReadOnlyAt(DateTimeOffset now) => IsReadOnlyAt(Status, ReadOnlyUntil, now);

    /// <summary>Members may not even read: suspended and past its read-only period (R-0023 FR-10).</summary>
    public bool IsClosedAt(DateTimeOffset now) => IsClosedAt(Status, ReadOnlyUntil, now);

    /// <summary><see cref="IsReadOnlyAt(DateTimeOffset)"/> for a building read without tracking.</summary>
    public static bool IsReadOnlyAt(TenantStatus status, DateTimeOffset? readOnlyUntil, DateTimeOffset now) =>
        status == TenantStatus.Archived || (status == TenantStatus.Suspended && !IsClosedAt(status, readOnlyUntil, now));

    /// <summary><see cref="IsClosedAt(DateTimeOffset)"/> for a building read without tracking.</summary>
    public static bool IsClosedAt(TenantStatus status, DateTimeOffset? readOnlyUntil, DateTimeOffset now) =>
        status == TenantStatus.Suspended && (readOnlyUntil is not { } until || now >= until);

    /// <summary>A new, active building without a route; its manager sets the route once (R-0023 FR-3).</summary>
    public static Tenant Create() => new() { Status = TenantStatus.Active };

    /// <summary>Sets the first route (R-0023 FR-3, AC-2): refused with <see cref="TenantErrors.RouteFixed"/> once the
    /// building has one. The caller records it in the route history.</summary>
    public Result<string> SetFirstRoute(string? route)
    {
        if (Route is not null)
        {
            return new DomainError(TenantErrors.RouteFixed);
        }

        var checkedRoute = NormalizeRoute(route, "route");
        if (checkedRoute.IsSuccess)
        {
            Route = checkedRoute.Value;
        }

        return checkedRoute;
    }

    /// <summary>Gives the building a new route (R-0023 FR-4), by the administrator. The caller keeps the old one in the
    /// route history, where it redirects to this one.</summary>
    public Result<string> ChangeRoute(string? route)
    {
        var checkedRoute = NormalizeRoute(route, "route");
        if (!checkedRoute.IsSuccess)
        {
            return checkedRoute;
        }

        if (checkedRoute.Value == Route)
        {
            return new DomainError(TenantErrors.RouteUnchanged, "route");
        }

        Route = checkedRoute.Value;
        return checkedRoute;
    }

    /// <summary>Suspends the building (R-0023 FR-10): read-only for its members for <paramref name="readOnlyDays"/> days
    /// (<see cref="DefaultReadOnlyDays"/> when null; 0 closes it at once), then closed to them. The
    /// <paramref name="reason"/> is shown to its members.</summary>
    public Result<TenantStatus> Suspend(string? reason, int? readOnlyDays, DateTimeOffset now)
    {
        var errors = new List<DomainError>();
        var text = TextRules.RequiredText(reason, ReasonMaxLength, "reason", errors);
        var days = readOnlyDays ?? DefaultReadOnlyDays;
        if (days is < 0 or > MaxReadOnlyDays)
        {
            errors.Add(new DomainError(TextRules.InvalidFormat, "readOnlyDays"));
        }

        if (errors.Count > 0)
        {
            return Result.Failure<TenantStatus>(errors);
        }

        if (Status != TenantStatus.Active)
        {
            return new DomainError(TenantErrors.StatusChangeNotAllowed);
        }

        Status = TenantStatus.Suspended;
        StatusReason = text;
        SuspendedAt = now;
        ReadOnlyUntil = now.AddDays(days);
        return Status;
    }

    /// <summary>Changes how long a suspended building stays read-only, counted from the day it was suspended (R-0023
    /// FR-10); a period that has already passed closes it at once.</summary>
    public Result<TenantStatus> ChangeReadOnlyPeriod(int readOnlyDays)
    {
        if (readOnlyDays is < 0 or > MaxReadOnlyDays)
        {
            return new DomainError(TextRules.InvalidFormat, "readOnlyDays");
        }

        if (Status != TenantStatus.Suspended || SuspendedAt is not { } since)
        {
            return new DomainError(TenantErrors.StatusChangeNotAllowed);
        }

        ReadOnlyUntil = since.AddDays(readOnlyDays);
        return Status;
    }

    /// <summary>Sets the building's own file limit, or the default again when null (R-0017 FR-1). Files its records have
    /// already stay as they are.</summary>
    public Result<TenantStatus> ChangeFileLimit(int? maxFileKilobytes)
    {
        if (maxFileKilobytes is < MinFileKilobytes or > MaxFileKilobytesLimit)
        {
            return new DomainError(TextRules.InvalidFormat, "maxFileKilobytes");
        }

        MaxFileKilobytes = maxFileKilobytes;
        return Status;
    }

    /// <summary>Opens a suspended or archived building again; an archived one is no longer due for deletion.</summary>
    public Result<TenantStatus> Reactivate()
    {
        if (Status == TenantStatus.Active)
        {
            return new DomainError(TenantErrors.StatusChangeNotAllowed);
        }

        Status = TenantStatus.Active;
        StatusReason = null;
        SuspendedAt = null;
        ReadOnlyUntil = null;
        ArchivedAt = null;
        DeleteAfter = null;
        return Status;
    }

    /// <summary>Makes the building read-only for its members and due for deletion after <paramref name="years"/>
    /// years (R-0023 FR-10).</summary>
    public Result<TenantStatus> Archive(int years, DateTimeOffset now)
    {
        if (!RetentionYears.Contains(years))
        {
            return new DomainError(TextRules.InvalidFormat, "retentionYears");
        }

        if (Status == TenantStatus.Archived)
        {
            return new DomainError(TenantErrors.StatusChangeNotAllowed);
        }

        Status = TenantStatus.Archived;
        StatusReason = null;
        SuspendedAt = null;
        ReadOnlyUntil = null;
        ArchivedAt = now;
        DeleteAfter = now.AddYears(years);
        return Status;
    }

    /// <summary>Checks a route against R-0023 FR-3 and returns it in lower case: 3 to 40 Latin lower-case letters,
    /// digits and hyphens, starting with a letter, and not a reserved word. Upper-case letters are accepted and lowered,
    /// since uniqueness ignores case.</summary>
    public static Result<string> NormalizeRoute(string? route, string field)
    {
        var text = route?.Trim().ToLowerInvariant() ?? "";
        if (text.Length == 0)
        {
            return new DomainError(TextRules.Required, field);
        }

        if (text.Length is < RouteMinLength or > RouteMaxLength || !RouteFormat().IsMatch(text))
        {
            return new DomainError(TenantErrors.RouteInvalid, field);
        }

        return ReservedRoutes.Contains(text) ? new DomainError(TenantErrors.RouteReserved, field) : text;
    }

    /// <summary>True when <paramref name="text"/> could be a route, so that it is worth looking up: the format and
    /// length of FR-3, already in lower case.</summary>
    public static bool LooksLikeRoute(string text) =>
        text.Length is >= RouteMinLength and <= RouteMaxLength && RouteFormat().IsMatch(text) && !ReservedRoutes.Contains(text);

    [GeneratedRegex("^[a-z][a-z0-9-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex RouteFormat();
}

/// <summary>
/// A route a building holds or held (R-0023 FR-4). The current route has a row too, so one unique index over the rows
/// still in use keeps a route from going to two buildings, and an old route from going to another building while it
/// redirects. An old route redirects to the building's current route until the administrator removes the redirect.
/// Central: read before any building is entered.
/// </summary>
public sealed class TenantRoute : TrackedEntity
{
    private TenantRoute()
    {
        Route = "";
    }

    public long TenantId { get; private set; }

    /// <summary>Lower case, checked by <see cref="Tenant.NormalizeRoute"/>.</summary>
    public string Route { get; private set; }

    /// <summary>When the redirect was removed and the route freed; null while the route is in use.</summary>
    public DateTimeOffset? RedirectRemovedAt { get; private set; }

    public static TenantRoute Record(long tenantId, string route) => new() { TenantId = tenantId, Route = route };

    public void RemoveRedirect(DateTimeOffset now) => RedirectRemovedAt = now;
}
