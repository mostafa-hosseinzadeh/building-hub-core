using BuildingHub.Api.Access;
using BuildingHub.Application.Ledger;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Errors;
using BuildingHub.Contracts.Ledger;
using Microsoft.AspNetCore.Mvc;

namespace BuildingHub.Api.Endpoints;

/// <summary>A building's ledger (R-0007), under <c>/buildings/{route}/ledger</c>: the chart of accounts, fiscal years,
/// the start of the books, the journal and the trial balance. Its manager changes it. POSTs that post entries need an <c>Idempotency-Key</c>
/// header (ADR 0010).</summary>
internal static class LedgerEndpoints
{
    public const string IdempotencyKeyHeader = "Idempotency-Key";

    public static RouteGroupBuilder MapLedgerEndpoints(this RouteGroupBuilder building)
    {
        var ledger = building.MapGroup("/ledger").WithTags("Ledger");
        MapAccounts(ledger.MapGroup("/accounts"));
        MapFiscalYears(ledger.MapGroup("/fiscal-years"));
        MapOpeningBalances(ledger.MapGroup("/opening-balances"));
        MapEntries(ledger.MapGroup("/entries"));

        ledger.MapGet("/trial-balance", async (DateOnly? from, DateOnly? to, TrialBalances balances, CancellationToken cancellationToken) =>
                Problems.From(await balances.GetAsync(from, to, cancellationToken)))
            .RequirePolicy(Policies.ManagementRead)
            .WithName("GetTrialBalance")
            .Produces<TrialBalanceResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest);
        return ledger;
    }

    private static void MapAccounts(RouteGroupBuilder accounts)
    {
        accounts.MapGet("/", async (long? fiscalYearId, LedgerAccounts service, CancellationToken cancellationToken) =>
                Problems.From(await service.ListAsync(fiscalYearId, cancellationToken)))
            .RequirePolicy(Policies.LedgerRead)
            .WithName("ListLedgerAccounts")
            .Produces<AccountsResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        accounts.MapPost("/", async (AddAccountRequest request, LedgerAccounts service, CancellationToken cancellationToken) =>
                Problems.From(await service.AddAsync(request, cancellationToken)))
            .RequirePolicy(Policies.BuildingConfiguration)
            .WithName("AddLedgerAccount")
            .Produces<AccountItem>()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        accounts.MapPost("/{id:long}/rename", async (long id, RenameAccountRequest request, LedgerAccounts service, CancellationToken cancellationToken) =>
                Problems.From(await service.RenameAsync(id, request, cancellationToken)))
            .RequirePolicy(Policies.BuildingConfiguration)
            .WithName("RenameLedgerAccount")
            .Produces<AccountItem>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        accounts.MapPost("/{id:long}/deactivate", async (long id, LedgerAccounts service, CancellationToken cancellationToken) =>
                Problems.From(await service.DeactivateAsync(id, cancellationToken)))
            .RequirePolicy(Policies.BuildingConfiguration)
            .WithName("DeactivateLedgerAccount")
            .Produces<AccountItem>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        accounts.MapPost("/{id:long}/activate", async (long id, LedgerAccounts service, CancellationToken cancellationToken) =>
                Problems.From(await service.ActivateAsync(id, cancellationToken)))
            .RequirePolicy(Policies.BuildingConfiguration)
            .WithName("ActivateLedgerAccount")
            .Produces<AccountItem>()
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static void MapFiscalYears(RouteGroupBuilder years)
    {
        years.MapGet("/", async (FiscalYearOperations service, CancellationToken cancellationToken) =>
                TypedResults.Ok(await service.ListAsync(cancellationToken)))
            .RequirePolicy(Policies.LedgerRead)
            .WithName("ListFiscalYears")
            .Produces<FiscalYearsResponse>();

        years.MapPost("/{id:long}/close", (
                long id,
                CloseFiscalYearRequest request,
                [FromHeader(Name = IdempotencyKeyHeader)] string? idempotencyKey,
                FiscalYearOperations service,
                CancellationToken cancellationToken) =>
                WithKeyAsync(idempotencyKey, key => service.CloseAsync(id, request, key, cancellationToken)))
            .RequirePolicy(Policies.BuildingConfiguration)
            .WithName("CloseFiscalYear")
            .Produces<FiscalYearClosingResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status423Locked);

        years.MapPost("/{id:long}/reopen", (
                long id,
                ReopenFiscalYearRequest request,
                [FromHeader(Name = IdempotencyKeyHeader)] string? idempotencyKey,
                FiscalYearOperations service,
                CancellationToken cancellationToken) =>
                WithKeyAsync(idempotencyKey, key => service.ReopenAsync(id, request, key, cancellationToken)))
            .RequirePolicy(Policies.BuildingConfiguration)
            .WithName("ReopenFiscalYear")
            .Produces<FiscalYearClosingResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status423Locked);

        years.MapPost("/start", async (ChangeFiscalYearStartRequest request, FiscalYearOperations service, CancellationToken cancellationToken) =>
                Problems.From(await service.ChangeStartAsync(request, cancellationToken)))
            .RequirePolicy(Policies.BuildingConfiguration)
            .WithName("ChangeFiscalYearStart")
            .Produces<FiscalYearsResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict);

        years.MapPost("/start/cancel", async (FiscalYearOperations service, CancellationToken cancellationToken) =>
                Problems.From(await service.CancelStartChangeAsync(cancellationToken)))
            .RequirePolicy(Policies.BuildingConfiguration)
            .WithName("CancelFiscalYearStartChange")
            .Produces<FiscalYearsResponse>()
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    /// <summary>The start of the books (R-0032).</summary>
    private static void MapOpeningBalances(RouteGroupBuilder opening)
    {
        opening.MapGet("/", async (StartOfBooks service, CancellationToken cancellationToken) => TypedResults.Ok(await service.GetAsync(cancellationToken)))
            .Reads<OpeningBalancesResponse>("GetOpeningBalances");

        // Every member may ask; the answer has the figures of the user's own tenures only (R-0032 FR-8, R-0004 FR-5).
        opening.MapGet("/own", async (OwnOpenings service, CancellationToken cancellationToken) => TypedResults.Ok(await service.GetAsync(cancellationToken)))
            .RequirePolicy(Policies.ScopedRead)
            .WithName("GetOwnOpeningBalances")
            .Produces<OwnOpeningBalances>()
            .ProducesProblem(StatusCodes.Status403Forbidden);

        opening.MapPost("/draft", async (OpeningFigures request, StartOfBooks service, CancellationToken cancellationToken) =>
                Problems.From(await service.SaveAsync(request, cancellationToken)))
            .Changes<OpeningBalancesResponse>("SaveOpeningBalances");

        opening.MapPost("/confirm", (
                ConfirmOpeningBalancesRequest request,
                [FromHeader(Name = IdempotencyKeyHeader)] string? idempotencyKey,
                StartOfBooks service,
                CancellationToken cancellationToken) =>
                WithKeyAsync(idempotencyKey, key => service.ConfirmAsync(request, key, cancellationToken)))
            .Posts<OpeningBalancesResponse>("ConfirmOpeningBalances")
            .ProducesProblem(StatusCodes.Status423Locked);

        opening.MapPost("/correct", (
                CorrectOpeningBalancesRequest request,
                [FromHeader(Name = IdempotencyKeyHeader)] string? idempotencyKey,
                StartOfBooks service,
                CancellationToken cancellationToken) =>
                WithKeyAsync(idempotencyKey, key => service.CorrectAsync(request, key, cancellationToken)))
            .Posts<OpeningBalancesResponse>("CorrectOpeningBalances")
            .ProducesProblem(StatusCodes.Status423Locked);
    }

    private static void MapEntries(RouteGroupBuilder entries)
    {
        entries.MapGet("/", async (
                long? fiscalYearId,
                JournalEntryKind? kind,
                FundCode? fund,
                string? account,
                string? search,
                long? blockId,
                bool? wholeBuilding,
                string? sort,
                string? dir,
                int? page,
                int? pageSize,
                Journal service,
                CancellationToken cancellationToken) =>
                Problems.From(await service.ListAsync(
                    new JournalFilter(fiscalYearId, kind, fund, account, search, blockId, wholeBuilding == true), sort, dir, page, pageSize, cancellationToken)))
            .RequirePolicy(Policies.LedgerRead)
            .WithName("ListJournalEntries")
            .Produces<PagedList<JournalEntryItem>>()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        entries.MapGet("/{id:long}", async (long id, Journal service, CancellationToken cancellationToken) =>
                Problems.From(await service.GetAsync(id, cancellationToken)))
            .RequirePolicy(Policies.LedgerRead)
            .WithName("GetJournalEntry")
            .Produces<JournalEntryDetails>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        entries.MapPost("/", (
                PostAdjustingEntryRequest request,
                [FromHeader(Name = IdempotencyKeyHeader)] string? idempotencyKey,
                Journal service,
                CancellationToken cancellationToken) =>
                WithKeyAsync(idempotencyKey, key => service.PostAdjustingAsync(request, key, cancellationToken)))
            .RequirePolicy(Policies.Management)
            .WithName("PostAdjustingEntry")
            .Produces<JournalEntryDetails>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        entries.MapPost("/{id:long}/reverse", (
                long id,
                ReverseEntryRequest request,
                [FromHeader(Name = IdempotencyKeyHeader)] string? idempotencyKey,
                Journal service,
                CancellationToken cancellationToken) =>
                WithKeyAsync(idempotencyKey, key => service.ReverseAsync(id, request, key, cancellationToken)))
            .RequirePolicy(Policies.Management)
            .WithName("ReverseJournalEntry")
            .Produces<JournalEntryDetails>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);
    }

    /// <summary>Runs a financial POST with the key of its header (ADR 0010).</summary>
    internal static async Task<IResult> WithKeyAsync<T>(string? header, Func<Guid, Task<Domain.Common.Result<T>>> run) =>
        Guid.TryParse(header, out var key) && key != Guid.Empty
            ? Problems.From(await run(key))
            : Problems.Of(ErrorCodes.IdempotencyKeyRequired, "The Idempotency-Key header must be a UUID.");
}
