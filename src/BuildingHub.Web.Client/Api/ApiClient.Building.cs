using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Common;

namespace BuildingHub.Web.Client.Api;

/// <summary>Setup, building settings and apartments (R-0001).</summary>
public sealed partial class ApiClient
{
    public Task<ApiResult<SetupResponse>> SetUpBuildingAsync(SetupRequest request) => PostAsync<SetupResponse>("building/setup", request);

    public Task<ApiResult<BuildingResponse>> GetBuildingAsync(CancellationToken cancellationToken = default) =>
        GetAsync<BuildingResponse>("building", cancellationToken);

    public Task<ApiResult<BuildingResponse>> SaveBuildingSettingsAsync(UpdateBuildingSettingsRequest request) =>
        PostAsync<BuildingResponse>("building/settings", request);

    public Task<ApiResult<PagedList<ApartmentSummary>>> ListApartmentsAsync(bool? active, int page, int pageSize, CancellationToken cancellationToken = default) =>
        GetAsync<PagedList<ApartmentSummary>>(
            "building/apartments" + Query(("active", active), ("sort", "number"), ("page", page), ("pageSize", pageSize)),
            cancellationToken);

    public Task<ApiResult<ApartmentDetails>> GetApartmentAsync(long id, CancellationToken cancellationToken = default) =>
        GetAsync<ApartmentDetails>($"building/apartments/{id}", cancellationToken);

    public Task<ApiResult<ApartmentDetails>> CreateApartmentAsync(CreateApartmentRequest request) =>
        PostAsync<ApartmentDetails>("building/apartments", request);

    public Task<ApiResult<ApartmentDetails>> UpdateApartmentAsync(long id, UpdateApartmentRequest request) =>
        PostAsync<ApartmentDetails>($"building/apartments/{id}/update", request);

    public Task<ApiResult<ApartmentDetails>> SetApartmentAttributesAsync(long id, SetApartmentAttributesRequest request) =>
        PostAsync<ApartmentDetails>($"building/apartments/{id}/attributes", request);

    public Task<ApiResult<ApartmentDetails>> SetApartmentActiveAsync(long id, bool active) =>
        PostAsync<ApartmentDetails>($"building/apartments/{id}/{(active ? "activate" : "deactivate")}");
}
