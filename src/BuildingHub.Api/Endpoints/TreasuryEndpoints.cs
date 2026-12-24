using BuildingHub.Api.Access;
using BuildingHub.Application.Charges;
using BuildingHub.Application.Treasury;
using BuildingHub.Contracts.Charges;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Ledger;
using BuildingHub.Contracts.Treasury;
using Microsoft.AspNetCore.Mvc;
using static BuildingHub.Api.Endpoints.LedgerEndpoints;

namespace BuildingHub.Api.Endpoints;

/// <summary>Money accounts and spending (R-0012, R-0029 FR-1 to FR-6), under <c>/buildings/{route}/treasury</c>, and the cost
/// categories (R-0008 FR-2). The active manager changes them; the auditor and the administrator read. POSTs that post
/// entries need an <c>Idempotency-Key</c> header (ADR 0010), changes of the bank account a TOTP code.</summary>
internal static class TreasuryEndpoints
{
    /// <summary>The banks of the installation (R-0029 FR-2), the same for every building.</summary>
    public static RouteGroupBuilder MapBankEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/banks", async (BankAccounts service, CancellationToken cancellationToken) =>
                TypedResults.Ok(await service.ListBanksAsync(cancellationToken)))
            .RequirePolicy(Policies.Authenticated)
            .WithTags("Treasury")
            .WithName("ListBanks");
        return api;
    }

    public static RouteGroupBuilder MapCostCategoryEndpoints(this RouteGroupBuilder building)
    {
        var categories = building.MapGroup("/charges/cost-categories").WithTags("Charges");
        categories.MapGet("/", async (CostCategories service, CancellationToken cancellationToken) =>
                TypedResults.Ok(await service.ListAsync(cancellationToken)))
            .RequirePolicy(Policies.ManagementRead)
            .WithName("ListCostCategories")
            .ProducesProblem(StatusCodes.Status403Forbidden);

        categories.MapPost("/", async (SaveCostCategoryRequest request, CostCategories service, CancellationToken cancellationToken) =>
                Problems.From(await service.AddAsync(request, cancellationToken)))
            .Changes<IReadOnlyList<CostCategoryItem>>("AddCostCategory");
        categories.MapPost("/{id:long}/update", async (long id, SaveCostCategoryRequest request, CostCategories service, CancellationToken cancellationToken) =>
                Problems.From(await service.UpdateAsync(id, request, cancellationToken)))
            .Changes<IReadOnlyList<CostCategoryItem>>("UpdateCostCategory");
        categories.MapPost("/{id:long}/deactivate", async (long id, CostCategories service, CancellationToken cancellationToken) =>
                Problems.From(await service.SetActiveAsync(id, false, cancellationToken)))
            .Changes<IReadOnlyList<CostCategoryItem>>("DeactivateCostCategory");
        categories.MapPost("/{id:long}/activate", async (long id, CostCategories service, CancellationToken cancellationToken) =>
                Problems.From(await service.SetActiveAsync(id, true, cancellationToken)))
            .Changes<IReadOnlyList<CostCategoryItem>>("ActivateCostCategory");
        return building;
    }

    public static RouteGroupBuilder MapTreasuryEndpoints(this RouteGroupBuilder building)
    {
        var treasury = building.MapGroup("/treasury").WithTags("Treasury");
        treasury.MapGet("/money", async (MoneyOverviews service, CancellationToken cancellationToken) =>
                TypedResults.Ok(await service.GetAsync(cancellationToken)))
            .RequirePolicy(Policies.ManagementRead)
            .WithName("GetMoneyOverview")
            .ProducesProblem(StatusCodes.Status403Forbidden);

        MapBankAccounts(treasury);
        MapTransfers(treasury.MapGroup("/transfers"));
        MapExpenses(treasury.MapGroup("/expenses"));
        MapOtherIncome(treasury.MapGroup("/other-income"));
        MapManagerAccounts(treasury);
        return building;
    }

    private static void MapBankAccounts(RouteGroupBuilder treasury)
    {
        var accounts = treasury.MapGroup("/bank-accounts");
        accounts.MapGet("/", async (BankAccounts service, CancellationToken cancellationToken) =>
                TypedResults.Ok(await service.ListAsync(cancellationToken)))
            .RequirePolicy(Policies.ManagementRead)
            .WithName("ListBankAccounts")
            .ProducesProblem(StatusCodes.Status403Forbidden);

        treasury.MapGet("/bank-account-changes", async (BankAccounts service, CancellationToken cancellationToken) =>
                TypedResults.Ok(await service.ListChangesAsync(cancellationToken)))
            .RequirePolicy(Policies.ManagementRead)
            .WithName("ListBankAccountChanges")
            .ProducesProblem(StatusCodes.Status403Forbidden);

        accounts.MapPost("/", async (SaveBankAccountRequest request, BankAccounts service, CancellationToken cancellationToken) =>
                Problems.From(await service.AddAsync(request, cancellationToken)))
            .Changes<IReadOnlyList<BankAccountItem>>("AddBankAccount")
            .ProducesProblem(StatusCodes.Status423Locked);
        accounts.MapPost("/{id:long}/update", async (long id, SaveBankAccountRequest request, BankAccounts service, CancellationToken cancellationToken) =>
                Problems.From(await service.UpdateAsync(id, request, cancellationToken)))
            .Changes<IReadOnlyList<BankAccountItem>>("UpdateBankAccount")
            .ProducesProblem(StatusCodes.Status423Locked);
        accounts.MapPost("/{id:long}/replace", (
                long id,
                ReplaceBankAccountRequest request,
                [FromHeader(Name = IdempotencyKeyHeader)] string? idempotencyKey,
                BankAccounts service,
                CancellationToken cancellationToken) =>
                WithKeyAsync(idempotencyKey, key => service.ReplaceAsync(id, request, key, cancellationToken)))
            .Posts<IReadOnlyList<BankAccountItem>>("ReplaceBankAccount")
            .ProducesProblem(StatusCodes.Status423Locked);
    }

    private static void MapTransfers(RouteGroupBuilder transfers)
    {
        transfers.MapGet("/", async (string? sort, string? dir, int? page, int? pageSize, Transfers service, CancellationToken cancellationToken) =>
                Problems.From(await service.ListAsync(sort, dir, page, pageSize, cancellationToken)))
            .RequirePolicy(Policies.ManagementRead)
            .WithName("ListTransfers")
            .Produces<PagedList<TransferItem>>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        transfers.MapPost("/cash-deposit", (
                DepositCashRequest request, [FromHeader(Name = IdempotencyKeyHeader)] string? idempotencyKey, Transfers service, CancellationToken cancellationToken) =>
                WithKeyAsync(idempotencyKey, key => service.DepositCashAsync(request, key, cancellationToken)))
            .Posts<TransferItem>("DepositCash");
        transfers.MapPost("/between-funds", (
                MoveBetweenFundsRequest request, [FromHeader(Name = IdempotencyKeyHeader)] string? idempotencyKey, Transfers service, CancellationToken cancellationToken) =>
                WithKeyAsync(idempotencyKey, key => service.MoveBetweenFundsAsync(request, key, cancellationToken)))
            .Posts<TransferItem>("MoveBetweenFunds");
        transfers.MapPost("/{id:long}/reverse", (
                long id, ReverseRecordRequest request, [FromHeader(Name = IdempotencyKeyHeader)] string? idempotencyKey, Transfers service, CancellationToken cancellationToken) =>
                WithKeyAsync(idempotencyKey, key => service.ReverseAsync(id, request, key, cancellationToken)))
            .Posts<TransferItem>("ReverseTransfer");
    }

    private static void MapExpenses(RouteGroupBuilder expenses)
    {
        expenses.MapGet("/", async (
                DateOnly? from,
                DateOnly? to,
                long? categoryId,
                FundCode? fund,
                long? blockId,
                bool? wholeBuilding,
                bool? withoutAttachment,
                bool? paidByManager,
                long? providerId,
                string? sort,
                string? dir,
                int? page,
                int? pageSize,
                Expenses service,
                CancellationToken cancellationToken) =>
                Problems.From(await service.ListAsync(
                    new ExpenseFilter(from, to, categoryId, fund, blockId, wholeBuilding == true, withoutAttachment == true, paidByManager == true, providerId),
                    sort,
                    dir,
                    page,
                    pageSize,
                    cancellationToken)))
            .RequirePolicy(Policies.ManagementRead)
            .WithName("ListExpenses")
            .Produces<ExpenseList>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        expenses.MapGet("/{id:long}", async (long id, Expenses service, CancellationToken cancellationToken) =>
                Problems.From(await service.GetAsync(id, cancellationToken)))
            .Reads<ExpenseDetails>("GetExpense");

        expenses.MapPost("/", (
                RecordExpenseRequest request, [FromHeader(Name = IdempotencyKeyHeader)] string? idempotencyKey, Expenses service, CancellationToken cancellationToken) =>
                WithKeyAsync(idempotencyKey, key => service.RecordAsync(request, key, cancellationToken)))
            .Posts<RecordExpenseResponse>("RecordExpense");
        expenses.MapPost("/{id:long}/files", async (long id, AddRecordFilesRequest request, Expenses service, CancellationToken cancellationToken) =>
                Problems.From(await service.AddFilesAsync(id, request, cancellationToken)))
            .Changes<ExpenseDetails>("AddExpenseFiles");
        expenses.MapPost("/{id:long}/reverse", (
                long id, ReverseRecordRequest request, [FromHeader(Name = IdempotencyKeyHeader)] string? idempotencyKey, Expenses service, CancellationToken cancellationToken) =>
                WithKeyAsync(idempotencyKey, key => service.ReverseAsync(id, request, key, cancellationToken)))
            .Posts<ExpenseDetails>("ReverseExpense");
    }

    private static void MapOtherIncome(RouteGroupBuilder income)
    {
        income.MapGet("/", async (
                long? fiscalYearId,
                long? blockId,
                bool? wholeBuilding,
                string? sort,
                string? dir,
                int? page,
                int? pageSize,
                OtherIncomes service,
                CancellationToken cancellationToken) =>
                Problems.From(await service.ListAsync(fiscalYearId, blockId, wholeBuilding == true, sort, dir, page, pageSize, cancellationToken)))
            .RequirePolicy(Policies.ManagementRead)
            .WithName("ListOtherIncome")
            .Produces<PagedList<OtherIncomeItem>>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        income.MapGet("/{id:long}", async (long id, OtherIncomes service, CancellationToken cancellationToken) =>
                Problems.From(await service.GetAsync(id, cancellationToken)))
            .Reads<OtherIncomeItem>("GetOtherIncome");

        income.MapPost("/", (
                RecordOtherIncomeRequest request, [FromHeader(Name = IdempotencyKeyHeader)] string? idempotencyKey, OtherIncomes service, CancellationToken cancellationToken) =>
                WithKeyAsync(idempotencyKey, key => service.RecordAsync(request, key, cancellationToken)))
            .Posts<OtherIncomeItem>("RecordOtherIncome");
        income.MapPost("/{id:long}/files", async (long id, AddRecordFilesRequest request, OtherIncomes service, CancellationToken cancellationToken) =>
                Problems.From(await service.AddFilesAsync(id, request, cancellationToken)))
            .Changes<OtherIncomeItem>("AddOtherIncomeFiles");
        income.MapPost("/{id:long}/reverse", (
                long id, ReverseRecordRequest request, [FromHeader(Name = IdempotencyKeyHeader)] string? idempotencyKey, OtherIncomes service, CancellationToken cancellationToken) =>
                WithKeyAsync(idempotencyKey, key => service.ReverseAsync(id, request, key, cancellationToken)))
            .Posts<OtherIncomeItem>("ReverseOtherIncome");
    }

    private static void MapManagerAccounts(RouteGroupBuilder treasury)
    {
        treasury.MapGet("/manager-accounts", async (ManagerAccounts service, CancellationToken cancellationToken) =>
                TypedResults.Ok(await service.ListAsync(cancellationToken)))
            .RequirePolicy(Policies.LedgerRead)
            .WithName("ListManagerAccounts")
            .ProducesProblem(StatusCodes.Status403Forbidden);

        var reimbursements = treasury.MapGroup("/reimbursements");
        reimbursements.MapGet("/{id:long}", async (long id, ManagerAccounts service, CancellationToken cancellationToken) =>
                Problems.From(await service.GetAsync(id, cancellationToken)))
            .Reads<ReimbursementDetails>("GetReimbursement");
        reimbursements.MapPost("/", (
                ReimburseManagerRequest request, [FromHeader(Name = IdempotencyKeyHeader)] string? idempotencyKey, ManagerAccounts service, CancellationToken cancellationToken) =>
                WithKeyAsync(idempotencyKey, key => service.ReimburseAsync(request, key, cancellationToken)))
            .Posts<ReimbursementDetails>("ReimburseManager");
        reimbursements.MapPost("/{id:long}/reverse", (
                long id, ReverseRecordRequest request, [FromHeader(Name = IdempotencyKeyHeader)] string? idempotencyKey, ManagerAccounts service, CancellationToken cancellationToken) =>
                WithKeyAsync(idempotencyKey, key => service.ReverseAsync(id, request, key, cancellationToken)))
            .Posts<ReimbursementDetails>("ReverseReimbursement");
    }

    private static void Reads<T>(this RouteHandlerBuilder endpoint, string name) => endpoint
        .RequirePolicy(Policies.ManagementRead)
        .WithName(name)
        .Produces<T>()
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound);

    /// <summary>What every change by the active manager has in common.</summary>
    private static RouteHandlerBuilder Changes<T>(this RouteHandlerBuilder endpoint, string name) => endpoint
        .RequirePolicy(Policies.Management)
        .WithName(name)
        .Produces<T>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict);

    /// <summary>A change that posts an entry, once per key.</summary>
    private static RouteHandlerBuilder Posts<T>(this RouteHandlerBuilder endpoint, string name) =>
        endpoint.Changes<T>(name).ProducesProblem(StatusCodes.Status422UnprocessableEntity);
}
