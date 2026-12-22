using System.Text.Json.Serialization;

namespace BuildingHub.Contracts.Tenancy;

/// <summary>Where a building is in its life (R-0023 FR-9, FR-10).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<BuildingStatus>))]
public enum BuildingStatus
{
    Active,
    Suspended,
    Archived,
}

/// <summary>The messengers the platform bot can run on (R-0021).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Messenger>))]
public enum Messenger
{
    Bale,
    Telegram,
}

/// <summary>A building's route (R-0023 FR-3): 3 to 40 Latin lower-case letters, digits and hyphens, starting with a
/// letter; upper case is accepted and lowered.</summary>
public sealed record RouteRequest(string Route);

/// <summary>The route that was set, in lower case.</summary>
public sealed record RouteResponse(long BuildingId, string Route);

/// <summary>A building in the administrator's list (R-0023 FR-9). <c>Route</c> is null until the manager sets it;
/// <c>StorageBytes</c> counts the files of the building's records; backups join in milestone 6.</summary>
public sealed record PlatformBuildingSummary(
    long Id,
    string? Route,
    string Name,
    BuildingStatus Status,
    string? ManagerName,
    int Apartments,
    int Members,
    long StorageBytes,
    DateTimeOffset? ManagerLastSignInAt);

/// <summary>A route the building holds or held. An old route redirects to the current one while
/// <c>RedirectRemovedAt</c> is null (R-0023 FR-4).</summary>
public sealed record BuildingRouteItem(string Route, bool Current, DateTimeOffset CreatedAt, DateTimeOffset? RedirectRemovedAt);

/// <summary>One building for the administrator: the list's columns, the suspension reason and dates, the archive dates
/// and the route history, newest first. A suspended building is read-only for its members until
/// <c>ReadOnlyUntil</c>, then closed to them (R-0023 FR-10). <c>MaxFileKilobytes</c> is the building's own limit on the
/// size of a file, or null for the default of 512 KB (R-0017 FR-1).</summary>
public sealed record PlatformBuildingDetails(
    PlatformBuildingSummary Building,
    string? StatusReason,
    DateTimeOffset? ArchivedAt,
    DateTimeOffset? DeleteAfter,
    IReadOnlyList<BuildingRouteItem> Routes,
    DateTimeOffset? SuspendedAt = null,
    DateTimeOffset? ReadOnlyUntil = null,
    int? MaxFileKilobytes = null);

/// <summary>Sets the largest file the building's records take, 100 to 5120 KB, or null for the default of 512 KB (R-0017
/// FR-1). Files stored before stay as they are.</summary>
public sealed record FileLimitRequest(int? MaxFileKilobytes);

/// <summary>Suspends a building (R-0023 FR-10); the reason is shown to its members. The building stays read-only for
/// its members for <c>ReadOnlyDays</c> days, 0 to 365 (30 when null; 0 closes it at once), then is closed to them.</summary>
public sealed record SuspendBuildingRequest(string Reason, int? ReadOnlyDays = null);

/// <summary>Changes how long a suspended building stays read-only, 0 to 365 days counted from the day it was
/// suspended (R-0023 FR-10).</summary>
public sealed record SuspensionPeriodRequest(int ReadOnlyDays);

/// <summary>Archives a building (R-0023 FR-10); it is deleted after 1, 2 or 5 years.</summary>
public sealed record ArchiveBuildingRequest(int RetentionYears);

/// <summary>The installation's settings (R-0023 FR-6, FR-11). <c>BotLink</c> is the link users open to start the
/// platform bot, or null while no bot user name is set.</summary>
public sealed record PlatformSettingsResponse(int LookupLimitPerDay, Messenger BotMessenger, string? BotUserName, string? BotLink, int MaxBuildingsPerUser = 3);

/// <summary>Changes the installation's settings. <c>LookupLimitPerDay</c> is 1 to 1000; <c>BotUserName</c> is the
/// bot's messenger user name, with or without <c>@</c>, or null.</summary>
public sealed record UpdatePlatformSettingsRequest(int LookupLimitPerDay, Messenger BotMessenger, string? BotUserName, int? MaxBuildingsPerUser = null);

/// <summary>The buildings the signed-in user created and may create (R-0023 FR-2).</summary>
public sealed record BuildingAllowanceResponse(bool Verified, int Created, int Limit);

public sealed record NewBuildingResponse(long Id);
