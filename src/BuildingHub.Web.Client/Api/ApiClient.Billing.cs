using BuildingHub.Contracts.Billing;
using BuildingHub.Contracts.Common;

namespace BuildingHub.Web.Client.Api;

/// <summary>Subscriptions (R-0026): the manager's subscription and claims in the building entered, and the
/// administrator's billing settings, prices, claims and one building's subscription.</summary>
public sealed partial class ApiClient
{
    public Task<ApiResult<SubscriptionResponse>> GetSubscriptionAsync(CancellationToken cancellationToken = default) =>
        GetAsync<SubscriptionResponse>(InBuilding("billing/subscription"), cancellationToken);

    public Task<ApiResult<SubscriptionClaimItem>> RegisterSubscriptionClaimAsync(RegisterSubscriptionClaimRequest request) =>
        PostAsync<SubscriptionClaimItem>(InBuilding("billing/claims"), request);

    /// <summary>The address of an accepted period's A4 receipt, for a link the browser downloads with the session's
    /// cookie (R-0026 FR-9).</summary>
    public string SubscriptionReceiptAddress(long periodId, string language) =>
        Prefix + InBuilding($"billing/periods/{periodId}/receipt") + Query(("language", language));

    public Task<ApiResult<BillingSettingsResponse>> GetBillingSettingsAsync(CancellationToken cancellationToken = default) =>
        GetAsync<BillingSettingsResponse>("platform/billing/settings", cancellationToken);

    public Task<ApiResult<BillingSettingsResponse>> UpdateBillingSettingsAsync(UpdateBillingSettingsRequest request) =>
        PostAsync<BillingSettingsResponse>("platform/billing/settings", request);

    public Task<ApiResult<BillingSettingsResponse>> SetSubscriptionPriceAsync(SetSubscriptionPriceRequest request) =>
        PostAsync<BillingSettingsResponse>("platform/billing/prices", request);

    public Task<ApiResult<BuildingSubscriptionResponse>> GetBuildingSubscriptionAsync(long buildingId, CancellationToken cancellationToken = default) =>
        GetAsync<BuildingSubscriptionResponse>($"platform/billing/buildings/{buildingId}", cancellationToken);

    public Task<ApiResult<BuildingSubscriptionResponse>> SetSubscriptionRequirementAsync(long buildingId, SetSubscriptionRequirementRequest request) =>
        PostAsync<BuildingSubscriptionResponse>($"platform/billing/buildings/{buildingId}/requirement", request);

    public Task<ApiResult<BuildingSubscriptionResponse>> SetTrialEndAsync(long buildingId, SetTrialEndRequest request) =>
        PostAsync<BuildingSubscriptionResponse>($"platform/billing/buildings/{buildingId}/trial", request);

    public Task<ApiResult<PagedList<SubscriptionClaimItem>>> ListSubscriptionClaimsAsync(
        string? state, long? buildingId, int page, int pageSize, CancellationToken cancellationToken = default) =>
        GetAsync<PagedList<SubscriptionClaimItem>>(
            "platform/billing/claims" + Query(("state", state), ("buildingId", buildingId), ("page", page), ("pageSize", pageSize)), cancellationToken);

    public Task<ApiResult<SubscriptionClaimItem>> AcceptClaimAsync(long id, SubscriptionClaimDecisionRequest request) =>
        PostAsync<SubscriptionClaimItem>($"platform/billing/claims/{id}/accept", request);

    public Task<ApiResult<SubscriptionClaimItem>> RejectClaimAsync(long id, SubscriptionClaimDecisionRequest request) =>
        PostAsync<SubscriptionClaimItem>($"platform/billing/claims/{id}/reject", request);

    public Task<ApiResult<SubscriptionClaimItem>> RequestClaimInformationAsync(long id, SubscriptionClaimDecisionRequest request) =>
        PostAsync<SubscriptionClaimItem>($"platform/billing/claims/{id}/request-information", request);
}
