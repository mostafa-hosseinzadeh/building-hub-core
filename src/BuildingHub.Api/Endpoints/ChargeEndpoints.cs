using BuildingHub.Api.Access;
using BuildingHub.Application.Charges;
using BuildingHub.Contracts.Charges;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Treasury;
using Microsoft.AspNetCore.Mvc;
using static BuildingHub.Api.Endpoints.LedgerEndpoints;

namespace BuildingHub.Api.Endpoints;

/// <summary>Charges and recurring charges (R-0008), under <c>/buildings/{route}/charges</c>. The active manager makes, issues and
/// reverses them; the auditor and the administrator read. Issuing and reversing need an <c>Idempotency-Key</c> header
/// (ADR 0010).</summary>
internal static class ChargeEndpoints
{
    public static RouteGroupBuilder MapChargeEndpoints(this RouteGroupBuilder building)
    {
        MapBatches(building.MapGroup("/charges/batches").WithTags("Charges"));
        MapRecurring(building.MapGroup("/charges/recurring").WithTags("Charges"));
        return building;
    }

    private static void MapBatches(RouteGroupBuilder batches)
    {
        batches.MapGet("/", async (
                long? fiscalYearId,
                ChargeBatchState? state,
                long? blockId,
                bool? wholeBuilding,
                long? recurringChargeId,
                string? sort,
                string? dir,
                int? page,
                int? pageSize,
                ChargeBatches service,
                CancellationToken cancellationToken) =>
                Problems.From(await service.ListAsync(
                    new ChargeFilter(fiscalYearId, state, blockId, wholeBuilding == true, recurringChargeId), sort, dir, page, pageSize, cancellationToken)))
            .RequirePolicy(Policies.ManagementRead)
            .WithName("ListCharges")
            .Produces<PagedList<ChargeItem>>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        batches.MapGet("/{id:long}", async (long id, ChargeBatches service, CancellationToken cancellationToken) =>
                Problems.From(await service.GetAsync(id, cancellationToken)))
            .Reads<ChargeDetails>("GetCharge");
        batches.MapGet("/{id:long}/preview", async (long id, ChargeBatches service, CancellationToken cancellationToken) =>
                Problems.From(await service.PreviewAsync(id, cancellationToken)))
            .Reads<ChargePreview>("PreviewCharge")
            .ProducesProblem(StatusCodes.Status409Conflict);

        batches.MapPost("/", async (SaveChargeRequest request, ChargeBatches service, CancellationToken cancellationToken) =>
                Problems.From(await service.AddAsync(request, cancellationToken)))
            .Changes<ChargeDetails>("AddCharge");
        batches.MapPost("/{id:long}/update", async (long id, SaveChargeRequest request, ChargeBatches service, CancellationToken cancellationToken) =>
                Problems.From(await service.UpdateAsync(id, request, cancellationToken)))
            .Changes<ChargeDetails>("UpdateCharge");
        batches.MapPost("/{id:long}/delete", async (long id, ChargeBatches service, CancellationToken cancellationToken) =>
                Problems.From(await service.DeleteAsync(id, cancellationToken)))
            .Changes<ChargeItem>("DeleteCharge");
        batches.MapPost("/{id:long}/issue", (
                long id, IssueChargeRequest request, [FromHeader(Name = IdempotencyKeyHeader)] string? idempotencyKey, ChargeBatches service, CancellationToken cancellationToken) =>
                WithKeyAsync(idempotencyKey, key => service.IssueAsync(id, request, key, cancellationToken)))
            .Posts<ChargeDetails>("IssueCharge");
        batches.MapPost("/{id:long}/reverse", (
                long id, ReverseRecordRequest request, [FromHeader(Name = IdempotencyKeyHeader)] string? idempotencyKey, ChargeBatches service, CancellationToken cancellationToken) =>
                WithKeyAsync(idempotencyKey, key => service.ReverseAsync(id, request, key, cancellationToken)))
            .Posts<ChargeDetails>("ReverseCharge");
    }

    private static void MapRecurring(RouteGroupBuilder recurring)
    {
        recurring.MapGet("/", async (RecurringCharges service, CancellationToken cancellationToken) =>
                TypedResults.Ok(await service.ListAsync(cancellationToken)))
            .RequirePolicy(Policies.ManagementRead)
            .WithName("ListRecurringCharges")
            .ProducesProblem(StatusCodes.Status403Forbidden);
        recurring.MapGet("/{id:long}", async (long id, RecurringCharges service, CancellationToken cancellationToken) =>
                Problems.From(await service.GetAsync(id, cancellationToken)))
            .Reads<RecurringChargeItem>("GetRecurringCharge");
        recurring.MapGet("/{id:long}/preview", async (long id, DateOnly from, DateOnly to, RecurringCharges service, CancellationToken cancellationToken) =>
                Problems.From(await service.PreviewAsync(id, from, to, cancellationToken)))
            .Reads<ChargePreview>("PreviewRecurringCharge")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict);

        recurring.MapPost("/", async (SaveRecurringChargeRequest request, RecurringCharges service, CancellationToken cancellationToken) =>
                Problems.From(await service.AddAsync(request, cancellationToken)))
            .Changes<RecurringChargeItem>("AddRecurringCharge");
        recurring.MapPost("/{id:long}/update", async (long id, SaveRecurringChargeRequest request, RecurringCharges service, CancellationToken cancellationToken) =>
                Problems.From(await service.UpdateAsync(id, request, cancellationToken)))
            .Changes<RecurringChargeItem>("UpdateRecurringCharge");
        recurring.MapPost("/{id:long}/stop", async (long id, RecurringCharges service, CancellationToken cancellationToken) =>
                Problems.From(await service.SetActiveAsync(id, false, cancellationToken)))
            .Changes<RecurringChargeItem>("StopRecurringCharge");
        recurring.MapPost("/{id:long}/resume", async (long id, RecurringCharges service, CancellationToken cancellationToken) =>
                Problems.From(await service.SetActiveAsync(id, true, cancellationToken)))
            .Changes<RecurringChargeItem>("ResumeRecurringCharge");
        recurring.MapPost("/{id:long}/draft", async (long id, DraftRecurringChargeRequest request, RecurringCharges service, CancellationToken cancellationToken) =>
                Problems.From(await service.AddDraftAsync(id, request, cancellationToken)))
            .Changes<ChargeDetails>("DraftRecurringCharge");
        recurring.MapPost("/{id:long}/issue", (
                long id,
                IssueRecurringChargeRequest request,
                [FromHeader(Name = IdempotencyKeyHeader)] string? idempotencyKey,
                RecurringCharges service,
                CancellationToken cancellationToken) =>
                WithKeyAsync(idempotencyKey, key => service.IssueAsync(id, request, key, cancellationToken)))
            .Posts<ChargeDetails>("IssueRecurringCharge");
    }
}
