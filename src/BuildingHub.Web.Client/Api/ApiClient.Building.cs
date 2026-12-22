using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Common;

namespace BuildingHub.Web.Client.Api;

/// <summary>Setup, and the settings and apartments of the building entered (R-0001).</summary>
public sealed partial class ApiClient
{
    /// <summary>The installation wizard: creates the first administrator (R-0023 FR-1).</summary>
    public Task<ApiResult<SetupResponse>> SetUpAsync(SetupRequest request) => PostAsync<SetupResponse>("setup", request);

    public Task<ApiResult<BuildingResponse>> GetBuildingAsync(CancellationToken cancellationToken = default) =>
        GetAsync<BuildingResponse>(InBuilding(""), cancellationToken);

    public Task<ApiResult<BuildingResponse>> SaveBuildingSettingsAsync(UpdateBuildingSettingsRequest request) =>
        PostAsync<BuildingResponse>(InBuilding("settings"), request);

    /// <summary>The blocks (R-0028); empty while the building has one. Every change answers the same list.</summary>
    public Task<ApiResult<IReadOnlyList<BlockItem>>> ListBlocksAsync(CancellationToken cancellationToken = default) =>
        GetAsync<IReadOnlyList<BlockItem>>(InBuilding("blocks"), cancellationToken);

    public Task<ApiResult<IReadOnlyList<BlockItem>>> DivideBuildingAsync(DivideBuildingRequest request) =>
        PostAsync<IReadOnlyList<BlockItem>>(InBuilding("blocks/divide"), request);

    public Task<ApiResult<IReadOnlyList<BlockItem>>> AddBlockAsync(SaveBlockRequest request) =>
        PostAsync<IReadOnlyList<BlockItem>>(InBuilding("blocks"), request);

    public Task<ApiResult<IReadOnlyList<BlockItem>>> RenameBlockAsync(long id, SaveBlockRequest request) =>
        PostAsync<IReadOnlyList<BlockItem>>(InBuilding($"blocks/{id}/rename"), request);

    public Task<ApiResult<IReadOnlyList<BlockItem>>> OrderBlocksAsync(OrderBlocksRequest request) =>
        PostAsync<IReadOnlyList<BlockItem>>(InBuilding("blocks/order"), request);

    public Task<ApiResult<IReadOnlyList<BlockItem>>> DeleteBlockAsync(long id) =>
        PostAsync<IReadOnlyList<BlockItem>>(InBuilding($"blocks/{id}/delete"));

    public Task<ApiResult<PagedList<ApartmentSummary>>> ListApartmentsAsync(
        bool? active, int page, int pageSize, long? blockId = null, CancellationToken cancellationToken = default) =>
        GetAsync<PagedList<ApartmentSummary>>(
            InBuilding("apartments") + Query(("active", active), ("blockId", blockId), ("sort", "number"), ("page", page), ("pageSize", pageSize)),
            cancellationToken);

    public Task<ApiResult<ApartmentDetails>> GetApartmentAsync(long id, CancellationToken cancellationToken = default) =>
        GetAsync<ApartmentDetails>(InBuilding($"apartments/{id}"), cancellationToken);

    public Task<ApiResult<ApartmentDetails>> CreateApartmentAsync(CreateApartmentRequest request) =>
        PostAsync<ApartmentDetails>(InBuilding("apartments"), request);

    public Task<ApiResult<ApartmentDetails>> UpdateApartmentAsync(long id, UpdateApartmentRequest request) =>
        PostAsync<ApartmentDetails>(InBuilding($"apartments/{id}/update"), request);

    public Task<ApiResult<ApartmentDetails>> MoveApartmentAsync(long id, MoveApartmentRequest request) =>
        PostAsync<ApartmentDetails>(InBuilding($"apartments/{id}/move"), request);

    public Task<ApiResult<ApartmentDetails>> SetApartmentAttributesAsync(long id, SetApartmentAttributesRequest request) =>
        PostAsync<ApartmentDetails>(InBuilding($"apartments/{id}/attributes"), request);

    public Task<ApiResult<ApartmentDetails>> SetApartmentActiveAsync(long id, bool active) =>
        PostAsync<ApartmentDetails>(InBuilding($"apartments/{id}/{(active ? "activate" : "deactivate")}"));
}
