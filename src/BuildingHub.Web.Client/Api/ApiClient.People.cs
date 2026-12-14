using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.People;

namespace BuildingHub.Web.Client.Api;

/// <summary>People, tenures, headcounts, vacancies and occupancy of the building entered (R-0002).</summary>
public sealed partial class ApiClient
{
    public Task<ApiResult<PagedList<PersonSummary>>> ListPersonsAsync(string? search, int page, int pageSize, CancellationToken cancellationToken = default) =>
        GetAsync<PagedList<PersonSummary>>(
            InBuilding("people/persons") + Query(("search", string.IsNullOrWhiteSpace(search) ? null : search.Trim()), ("sort", "name"), ("page", page), ("pageSize", pageSize)),
            cancellationToken);

    public Task<ApiResult<PersonSummary>> GetPersonAsync(long id, CancellationToken cancellationToken = default) =>
        GetAsync<PersonSummary>(InBuilding($"people/persons/{id}"), cancellationToken);

    public Task<ApiResult<PersonSummary>> CreatePersonAsync(SavePersonRequest request) => PostAsync<PersonSummary>(InBuilding("people/persons"), request);

    public Task<ApiResult<PersonSummary>> UpdatePersonAsync(long id, SavePersonRequest request) =>
        PostAsync<PersonSummary>(InBuilding($"people/persons/{id}/update"), request);

    public Task<ApiResult<IssuedCodeResponse>> InvitePersonAsync(long id) => PostAsync<IssuedCodeResponse>(InBuilding($"people/persons/{id}/invite"));

    public Task<ApiResult<PagedList<TenureSummary>>> ListTenuresAsync(
        long? apartmentId,
        long? personId,
        DateOnly? activeOn = null,
        int page = 1,
        int pageSize = 100,
        CancellationToken cancellationToken = default) =>
        GetAsync<PagedList<TenureSummary>>(
            InBuilding("people/tenures") + Query(("apartmentId", apartmentId), ("personId", personId), ("activeOn", activeOn), ("page", page), ("pageSize", pageSize)),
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
