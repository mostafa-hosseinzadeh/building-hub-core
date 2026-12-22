using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Messaging;
using BuildingHub.Contracts.Tenancy;

namespace BuildingHub.Web.Client.Api;

/// <summary>The administrator's buildings, platform settings and platform bot, and a building's first route (R-0023
/// FR-3, FR-4, FR-6, FR-9 to FR-11; R-0021 FR-1).</summary>
public sealed partial class ApiClient
{
    public Task<ApiResult<PagedList<PlatformBuildingSummary>>> ListPlatformBuildingsAsync(
        string? search, BuildingStatus? status, int page, int pageSize, CancellationToken cancellationToken = default) =>
        GetAsync<PagedList<PlatformBuildingSummary>>(
            "platform/buildings" + Query(("search", search), ("status", status?.ToString()), ("page", page), ("pageSize", pageSize)),
            cancellationToken);

    public Task<ApiResult<PlatformBuildingDetails>> GetPlatformBuildingAsync(long id, CancellationToken cancellationToken = default) =>
        GetAsync<PlatformBuildingDetails>($"platform/buildings/{id}", cancellationToken);

    public Task<ApiResult<RouteResponse>> RemoveRedirectAsync(long id, RouteRequest request) =>
        PostAsync<RouteResponse>($"platform/buildings/{id}/redirects/remove", request);

    public Task<ApiResult<PlatformBuildingDetails>> ChangeSuspensionPeriodAsync(long id, SuspensionPeriodRequest request) =>
        PostAsync<PlatformBuildingDetails>($"platform/buildings/{id}/suspension", request);

    public Task<ApiResult<PlatformBuildingDetails>> ChangeFileLimitAsync(long id, FileLimitRequest request) =>
        PostAsync<PlatformBuildingDetails>($"platform/buildings/{id}/file-limit", request);

    public Task<ApiResult<PlatformBuildingDetails>> SuspendBuildingAsync(long id, SuspendBuildingRequest request) =>
        PostAsync<PlatformBuildingDetails>($"platform/buildings/{id}/suspend", request);

    public Task<ApiResult<PlatformBuildingDetails>> ReactivateBuildingAsync(long id) =>
        PostAsync<PlatformBuildingDetails>($"platform/buildings/{id}/reactivate");

    public Task<ApiResult<PlatformBuildingDetails>> ArchiveBuildingAsync(long id, ArchiveBuildingRequest request) =>
        PostAsync<PlatformBuildingDetails>($"platform/buildings/{id}/archive", request);

    public Task<ApiResult<PlatformSettingsResponse>> GetPlatformSettingsAsync(CancellationToken cancellationToken = default) =>
        GetAsync<PlatformSettingsResponse>("platform/settings", cancellationToken);

    public Task<ApiResult<PlatformSettingsResponse>> UpdatePlatformSettingsAsync(UpdatePlatformSettingsRequest request) =>
        PostAsync<PlatformSettingsResponse>("platform/settings", request);

    public Task<ApiResult<BotSettingsResponse>> GetBotSettingsAsync(CancellationToken cancellationToken = default) =>
        GetAsync<BotSettingsResponse>("platform/bot", cancellationToken);

    public Task<ApiResult<BotSettingsResponse>> UpdateBotSettingsAsync(UpdateBotSettingsRequest request) =>
        PostAsync<BotSettingsResponse>("platform/bot", request);

    public Task<ApiResult<BotSettingsResponse>> ConnectBotAsync() => PostAsync<BotSettingsResponse>("platform/bot/connect");

    /// <summary>The manager sets the route of a building that has none yet, once (R-0023 FR-3, AC-2).</summary>
    public Task<ApiResult<RouteResponse>> SetFirstRouteAsync(long buildingId, RouteRequest request) =>
        PostAsync<RouteResponse>($"access/buildings/{buildingId}/route", request);
}
