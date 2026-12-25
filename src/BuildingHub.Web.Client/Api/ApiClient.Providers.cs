using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.People;

namespace BuildingHub.Web.Client.Api;

/// <summary>Whom the building pays, and where: its providers' payment details and its managers' own (R-0027).</summary>
public sealed partial class ApiClient
{
    /// <summary>The kinds of service, the same in every building.</summary>
    public Task<ApiResult<IReadOnlyList<ServiceCategoryItem>>> ListServiceCategoriesAsync(CancellationToken cancellationToken = default) =>
        GetAsync<IReadOnlyList<ServiceCategoryItem>>("service-categories", cancellationToken);

    /// <summary>Providers by name.</summary>
    public Task<ApiResult<PagedList<ProviderSummary>>> ListProvidersAsync(
        string? search, long? categoryId, int page, int pageSize, CancellationToken cancellationToken = default) =>
        GetAsync<PagedList<ProviderSummary>>(
            InBuilding("people/providers") + Query(
                ("search", string.IsNullOrWhiteSpace(search) ? null : search.Trim()), ("categoryId", categoryId), ("sort", "name"), ("dir", "asc"), ("page", page), ("pageSize", pageSize)),
            cancellationToken);

    public Task<ApiResult<ProviderDetails>> GetProviderAsync(long id, CancellationToken cancellationToken = default) =>
        GetAsync<ProviderDetails>(InBuilding($"people/providers/{id}"), cancellationToken);

    public Task<ApiResult<SaveProviderResponse>> AddProviderAsync(SaveProviderRequest request) =>
        PostAsync<SaveProviderResponse>(InBuilding("people/providers"), request);

    /// <summary>Changes a provider, or makes another record of the building one.</summary>
    public Task<ApiResult<SaveProviderResponse>> UpdateProviderAsync(long id, SaveProviderRequest request) =>
        PostAsync<SaveProviderResponse>(InBuilding($"people/providers/{id}/update"), request);

    /// <summary>The managers' own details by term, as far as the user may see them.</summary>
    public Task<ApiResult<IReadOnlyList<ManagerPaymentDetails>>> ListManagerPaymentDetailsAsync(CancellationToken cancellationToken = default) =>
        GetAsync<IReadOnlyList<ManagerPaymentDetails>>(InBuilding("people/manager-payment-details"), cancellationToken);

    /// <summary>The changes of the last 30 days (R-0027 FR-7).</summary>
    public Task<ApiResult<IReadOnlyList<PaymentDetailChange>>> ListPaymentDetailChangesAsync(CancellationToken cancellationToken = default) =>
        GetAsync<IReadOnlyList<PaymentDetailChange>>(InBuilding("people/payment-detail-changes"), cancellationToken);

    /// <summary>Adds a detail of a provider, or of the signed-in manager when <paramref name="providerId"/> is null.</summary>
    public Task<ApiResult<IReadOnlyList<PaymentDetailItem>>> AddPaymentDetailAsync(long? providerId, SavePaymentDetailRequest request) =>
        PostAsync<IReadOnlyList<PaymentDetailItem>>(PaymentDetails(providerId), request);

    public Task<ApiResult<IReadOnlyList<PaymentDetailItem>>> UpdatePaymentDetailAsync(long? providerId, long id, SavePaymentDetailRequest request) =>
        PostAsync<IReadOnlyList<PaymentDetailItem>>($"{PaymentDetails(providerId)}/{id}/update", request);

    public Task<ApiResult<IReadOnlyList<PaymentDetailItem>>> MakePaymentDetailDefaultAsync(long? providerId, long id, PaymentDetailCodeRequest request) =>
        PostAsync<IReadOnlyList<PaymentDetailItem>>($"{PaymentDetails(providerId)}/{id}/default", request);

    public Task<ApiResult<IReadOnlyList<PaymentDetailItem>>> DeletePaymentDetailAsync(long? providerId, long id, PaymentDetailCodeRequest request) =>
        PostAsync<IReadOnlyList<PaymentDetailItem>>($"{PaymentDetails(providerId)}/{id}/delete", request);

    private string PaymentDetails(long? providerId) =>
        InBuilding(providerId is { } id ? $"people/providers/{id}/payment-details" : "people/manager-payment-details");
}
