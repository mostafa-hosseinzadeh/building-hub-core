using BuildingHub.Contracts.Charges;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Treasury;

namespace BuildingHub.Web.Client.Api;

/// <summary>What the list of charges is filtered by; null means everything.</summary>
public sealed record ChargeQuery(long? FiscalYearId = null, ChargeBatchState? State = null, long? BlockId = null, bool WholeBuilding = false);

/// <summary>The charges and recurring charges of the building entered (R-0008).</summary>
public sealed partial class ApiClient
{
    public Task<ApiResult<PagedList<ChargeItem>>> ListChargesAsync(ChargeQuery query, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        return GetAsync<PagedList<ChargeItem>>(
            InBuilding("charges/batches") + Query(
                ("fiscalYearId", query.FiscalYearId),
                ("state", query.State),
                ("blockId", query.BlockId),
                ("wholeBuilding", query.WholeBuilding ? "true" : null),
                ("page", page),
                ("pageSize", pageSize)),
            cancellationToken);
    }

    public Task<ApiResult<ChargeDetails>> GetChargeAsync(long id, CancellationToken cancellationToken = default) =>
        GetAsync<ChargeDetails>(InBuilding($"charges/batches/{id}"), cancellationToken);

    public Task<ApiResult<ChargeDetails>> AddChargeAsync(SaveChargeRequest request) => PostAsync<ChargeDetails>(InBuilding("charges/batches"), request);

    public Task<ApiResult<ChargeDetails>> UpdateChargeAsync(long id, SaveChargeRequest request) =>
        PostAsync<ChargeDetails>(InBuilding($"charges/batches/{id}/update"), request);

    public Task<ApiResult<ChargeItem>> DeleteChargeAsync(long id) => PostAsync<ChargeItem>(InBuilding($"charges/batches/{id}/delete"));

    public Task<ApiResult<ChargePreview>> PreviewChargeAsync(long id, CancellationToken cancellationToken = default) =>
        GetAsync<ChargePreview>(InBuilding($"charges/batches/{id}/preview"), cancellationToken);

    public Task<ApiResult<ChargeDetails>> IssueChargeAsync(long id, IssueChargeRequest request, Guid key) =>
        PostOnceAsync<ChargeDetails>(InBuilding($"charges/batches/{id}/issue"), request, key);

    public Task<ApiResult<ChargeDetails>> ReverseChargeAsync(long id, ReverseRecordRequest request, Guid key) =>
        PostOnceAsync<ChargeDetails>(InBuilding($"charges/batches/{id}/reverse"), request, key);

    public Task<ApiResult<IReadOnlyList<RecurringChargeItem>>> ListRecurringChargesAsync(CancellationToken cancellationToken = default) =>
        GetAsync<IReadOnlyList<RecurringChargeItem>>(InBuilding("charges/recurring"), cancellationToken);

    public Task<ApiResult<RecurringChargeItem>> GetRecurringChargeAsync(long id, CancellationToken cancellationToken = default) =>
        GetAsync<RecurringChargeItem>(InBuilding($"charges/recurring/{id}"), cancellationToken);

    /// <summary>Adds a recurring charge, or changes <paramref name="id"/>.</summary>
    public Task<ApiResult<RecurringChargeItem>> SaveRecurringChargeAsync(long? id, SaveRecurringChargeRequest request) =>
        PostAsync<RecurringChargeItem>(InBuilding(id is { } known ? $"charges/recurring/{known}/update" : "charges/recurring"), request);

    public Task<ApiResult<RecurringChargeItem>> SetRecurringChargeActiveAsync(long id, bool active) =>
        PostAsync<RecurringChargeItem>(InBuilding($"charges/recurring/{id}/{(active ? "resume" : "stop")}"));

    public Task<ApiResult<ChargePreview>> PreviewRecurringChargeAsync(long id, DateOnly from, DateOnly to, CancellationToken cancellationToken = default) =>
        GetAsync<ChargePreview>(InBuilding($"charges/recurring/{id}/preview") + Query(("from", from), ("to", to)), cancellationToken);

    public Task<ApiResult<ChargeDetails>> DraftRecurringChargeAsync(long id, DraftRecurringChargeRequest request) =>
        PostAsync<ChargeDetails>(InBuilding($"charges/recurring/{id}/draft"), request);

    public Task<ApiResult<ChargeDetails>> IssueRecurringChargeAsync(long id, IssueRecurringChargeRequest request, Guid key) =>
        PostOnceAsync<ChargeDetails>(InBuilding($"charges/recurring/{id}/issue"), request, key);
}
