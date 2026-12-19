using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.People;
using BuildingHub.Contracts.Tenancy;

namespace BuildingHub.Web.Client.Api;

/// <summary>People, tenures, headcounts, vacancies and occupancy of the building entered (R-0002).</summary>
public sealed partial class ApiClient
{
    public Task<ApiResult<PagedList<PartySummary>>> ListPersonsAsync(string? search, int page, int pageSize, CancellationToken cancellationToken = default) =>
        GetAsync<PagedList<PartySummary>>(
            InBuilding("people/parties") + Query(("search", string.IsNullOrWhiteSpace(search) ? null : search.Trim()), ("sort", "name"), ("page", page), ("pageSize", pageSize)),
            cancellationToken);

    public Task<ApiResult<PartySummary>> GetPersonAsync(long id, CancellationToken cancellationToken = default) =>
        GetAsync<PartySummary>(InBuilding($"people/parties/{id}"), cancellationToken);

    public Task<ApiResult<SavePartyResponse>> CreatePersonAsync(SavePartyRequest request) => PostAsync<SavePartyResponse>(InBuilding("people/parties"), request);

    public Task<ApiResult<SavePartyResponse>> UpdatePersonAsync(long id, SavePartyRequest request) =>
        PostAsync<SavePartyResponse>(InBuilding($"people/parties/{id}/update"), request);

    public Task<ApiResult<PartySummary>> MergePersonAsync(long id, MergePartiesRequest request) =>
        PostAsync<PartySummary>(InBuilding($"people/parties/{id}/merge"), request);

    public Task<ApiResult<MobileLookupResponse>> LookUpMobileAsync(MobileLookupRequest request) =>
        PostAsync<MobileLookupResponse>(InBuilding("people/parties/lookup"), request);

    public Task<ApiResult<PartyInvitationResponse>> GetPartyInvitationAsync(long id, CancellationToken cancellationToken = default) =>
        GetAsync<PartyInvitationResponse>(InBuilding($"people/parties/{id}/invitation"), cancellationToken);

    public Task<ApiResult<PartyInvitationResponse>> InviteAgainAsync(long id) =>
        PostAsync<PartyInvitationResponse>(InBuilding($"people/parties/{id}/invite-again"));

    public Task<ApiResult<PartyInvitationResponse>> ConfirmLinkAsync(long id) =>
        PostAsync<PartyInvitationResponse>(InBuilding($"people/parties/{id}/confirm-link"));

    public Task<ApiResult<PartyInvitationResponse>> ReleaseNumberAsync(long id, ReleaseNumberRequest request) =>
        PostAsync<PartyInvitationResponse>(InBuilding($"people/parties/{id}/release-number"), request);

    public Task<ApiResult<IReadOnlyList<RoleAssignmentItem>>> ListPartyRolesAsync(long partyId, CancellationToken cancellationToken = default) =>
        GetAsync<IReadOnlyList<RoleAssignmentItem>>(InBuilding("access/role-assignments") + Query(("partyId", partyId)), cancellationToken);

    public Task<ApiResult<RoleAssignmentItem>> AssignPartyRoleAsync(AssignBuildingRoleRequest request) =>
        PostAsync<RoleAssignmentItem>(InBuilding("access/role-assignments"), request);

    public Task<ApiResult<RoleAssignmentItem>> EndPartyRoleAsync(long id, EndRoleAssignmentRequest request) =>
        PostAsync<RoleAssignmentItem>(InBuilding($"access/role-assignments/{id}/end"), request);

    public Task<ApiResult<PagedList<TenureSummary>>> ListTenuresAsync(
        long? apartmentId,
        long? partyId,
        DateOnly? activeOn = null,
        int page = 1,
        int pageSize = 100,
        CancellationToken cancellationToken = default) =>
        GetAsync<PagedList<TenureSummary>>(
            InBuilding("people/tenures") + Query(("apartmentId", apartmentId), ("partyId", partyId), ("activeOn", activeOn), ("page", page), ("pageSize", pageSize)),
            cancellationToken);

    public Task<ApiResult<CreateTenureResponse>> CreateTenureAsync(CreateTenureRequest request) =>
        PostAsync<CreateTenureResponse>(InBuilding("people/tenures"), request);

    public Task<ApiResult<TenureSummary>> UpdateTenureAsync(long id, UpdateTenureRequest request) =>
        PostAsync<TenureSummary>(InBuilding($"people/tenures/{id}/update"), request);

    public Task<ApiResult<TenureSummary>> EndTenureAsync(long id, EndTenureRequest request) =>
        PostAsync<TenureSummary>(InBuilding($"people/tenures/{id}/end"), request);

    public Task<ApiResult<IReadOnlyList<HeadcountItem>>> ListHeadcountsAsync(long apartmentId, CancellationToken cancellationToken = default) =>
        GetAsync<IReadOnlyList<HeadcountItem>>(InBuilding("people/headcounts") + Query(("apartmentId", apartmentId)), cancellationToken);

    public Task<ApiResult<HeadcountItem>> CreateHeadcountAsync(CreateHeadcountRequest request) =>
        PostAsync<HeadcountItem>(InBuilding("people/headcounts"), request);

    public Task<ApiResult<HeadcountItem>> UpdateHeadcountAsync(long id, UpdateHeadcountRequest request) =>
        PostAsync<HeadcountItem>(InBuilding($"people/headcounts/{id}/update"), request);

    public Task<ApiResult<HeadcountItem>> DeleteHeadcountAsync(long id) => PostAsync<HeadcountItem>(InBuilding($"people/headcounts/{id}/delete"));

    public Task<ApiResult<IReadOnlyList<VacancyItem>>> ListVacanciesAsync(long apartmentId, CancellationToken cancellationToken = default) =>
        GetAsync<IReadOnlyList<VacancyItem>>(InBuilding("people/vacancies") + Query(("apartmentId", apartmentId)), cancellationToken);

    public Task<ApiResult<VacancyItem>> CreateVacancyAsync(CreateVacancyRequest request) => PostAsync<VacancyItem>(InBuilding("people/vacancies"), request);

    public Task<ApiResult<VacancyItem>> UpdateVacancyAsync(long id, UpdateVacancyRequest request) =>
        PostAsync<VacancyItem>(InBuilding($"people/vacancies/{id}/update"), request);

    public Task<ApiResult<VacancyItem>> DeleteVacancyAsync(long id) => PostAsync<VacancyItem>(InBuilding($"people/vacancies/{id}/delete"));

    public Task<ApiResult<OccupancyResponse>> GetOccupancyAsync(long apartmentId, DateOnly from, DateOnly to, CancellationToken cancellationToken = default) =>
        GetAsync<OccupancyResponse>(InBuilding("people/occupancy") + Query(("apartmentId", apartmentId), ("from", from), ("to", to)), cancellationToken);
}
