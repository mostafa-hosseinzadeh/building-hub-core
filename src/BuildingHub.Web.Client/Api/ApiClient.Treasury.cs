using BuildingHub.Contracts.Charges;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Treasury;

namespace BuildingHub.Web.Client.Api;

/// <summary>What the list of expenses is filtered by; null means everything.</summary>
public sealed record ExpenseQuery(
    DateOnly? From = null,
    DateOnly? To = null,
    long? CategoryId = null,
    BuildingHub.Contracts.Ledger.FundCode? Fund = null,
    long? BlockId = null,
    bool WholeBuilding = false,
    bool WithoutAttachment = false,
    bool PaidByManager = false,
    long? ProviderId = null);

/// <summary>The money of the building entered: its bank account and cash box, expenses, other income, moves of money and
/// what it owes its managers (R-0012, R-0029), with the cost categories (R-0008 FR-2).</summary>
public sealed partial class ApiClient
{
    /// <summary>The banks of the installation, for the bank account (R-0029 FR-2).</summary>
    public Task<ApiResult<IReadOnlyList<BankItem>>> ListBanksAsync(CancellationToken cancellationToken = default) =>
        GetAsync<IReadOnlyList<BankItem>>("banks", cancellationToken);

    public Task<ApiResult<IReadOnlyList<CostCategoryItem>>> ListCostCategoriesAsync(CancellationToken cancellationToken = default) =>
        GetAsync<IReadOnlyList<CostCategoryItem>>(InBuilding("charges/cost-categories"), cancellationToken);

    public Task<ApiResult<IReadOnlyList<CostCategoryItem>>> AddCostCategoryAsync(SaveCostCategoryRequest request) =>
        PostAsync<IReadOnlyList<CostCategoryItem>>(InBuilding("charges/cost-categories"), request);

    public Task<ApiResult<IReadOnlyList<CostCategoryItem>>> UpdateCostCategoryAsync(long id, SaveCostCategoryRequest request) =>
        PostAsync<IReadOnlyList<CostCategoryItem>>(InBuilding($"charges/cost-categories/{id}/update"), request);

    public Task<ApiResult<IReadOnlyList<CostCategoryItem>>> SetCostCategoryActiveAsync(long id, bool active) =>
        PostAsync<IReadOnlyList<CostCategoryItem>>(InBuilding($"charges/cost-categories/{id}/{(active ? "activate" : "deactivate")}"));

    public Task<ApiResult<MoneyOverview>> GetMoneyAsync(CancellationToken cancellationToken = default) =>
        GetAsync<MoneyOverview>(InBuilding("treasury/money"), cancellationToken);

    public Task<ApiResult<IReadOnlyList<BankAccountItem>>> ListBankAccountsAsync(CancellationToken cancellationToken = default) =>
        GetAsync<IReadOnlyList<BankAccountItem>>(InBuilding("treasury/bank-accounts"), cancellationToken);

    public Task<ApiResult<IReadOnlyList<BankAccountChange>>> ListBankAccountChangesAsync(CancellationToken cancellationToken = default) =>
        GetAsync<IReadOnlyList<BankAccountChange>>(InBuilding("treasury/bank-account-changes"), cancellationToken);

    public Task<ApiResult<IReadOnlyList<BankAccountItem>>> AddBankAccountAsync(SaveBankAccountRequest request) =>
        PostAsync<IReadOnlyList<BankAccountItem>>(InBuilding("treasury/bank-accounts"), request);

    public Task<ApiResult<IReadOnlyList<BankAccountItem>>> UpdateBankAccountAsync(long id, SaveBankAccountRequest request) =>
        PostAsync<IReadOnlyList<BankAccountItem>>(InBuilding($"treasury/bank-accounts/{id}/update"), request);

    public Task<ApiResult<IReadOnlyList<BankAccountItem>>> ReplaceBankAccountAsync(long id, ReplaceBankAccountRequest request, Guid key) =>
        PostOnceAsync<IReadOnlyList<BankAccountItem>>(InBuilding($"treasury/bank-accounts/{id}/replace"), request, key);

    public Task<ApiResult<PagedList<TransferItem>>> ListTransfersAsync(int page, int pageSize, CancellationToken cancellationToken = default) =>
        GetAsync<PagedList<TransferItem>>(InBuilding("treasury/transfers") + Query(("page", page), ("pageSize", pageSize)), cancellationToken);

    public Task<ApiResult<TransferItem>> DepositCashAsync(DepositCashRequest request, Guid key) =>
        PostOnceAsync<TransferItem>(InBuilding("treasury/transfers/cash-deposit"), request, key);

    public Task<ApiResult<TransferItem>> MoveBetweenFundsAsync(MoveBetweenFundsRequest request, Guid key) =>
        PostOnceAsync<TransferItem>(InBuilding("treasury/transfers/between-funds"), request, key);

    public Task<ApiResult<TransferItem>> ReverseTransferAsync(long id, ReverseRecordRequest request, Guid key) =>
        PostOnceAsync<TransferItem>(InBuilding($"treasury/transfers/{id}/reverse"), request, key);

    /// <summary>Expenses, the latest date first.</summary>
    public Task<ApiResult<ExpenseList>> ListExpensesAsync(ExpenseQuery filter, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        return GetAsync<ExpenseList>(
            InBuilding("treasury/expenses") + Query(
                ("from", filter.From), ("to", filter.To), ("categoryId", filter.CategoryId), ("fund", filter.Fund?.ToString()), ("blockId", filter.BlockId),
                ("wholeBuilding", filter.WholeBuilding ? true : null), ("withoutAttachment", filter.WithoutAttachment ? true : null),
                ("paidByManager", filter.PaidByManager ? true : null), ("providerId", filter.ProviderId), ("sort", "date"), ("dir", "desc"),
                ("page", page), ("pageSize", pageSize)),
            cancellationToken);
    }

    public Task<ApiResult<ExpenseDetails>> GetExpenseAsync(long id, CancellationToken cancellationToken = default) =>
        GetAsync<ExpenseDetails>(InBuilding($"treasury/expenses/{id}"), cancellationToken);

    public Task<ApiResult<RecordExpenseResponse>> RecordExpenseAsync(RecordExpenseRequest request, Guid key) =>
        PostOnceAsync<RecordExpenseResponse>(InBuilding("treasury/expenses"), request, key);

    public Task<ApiResult<ExpenseDetails>> AddExpenseFilesAsync(long id, AddRecordFilesRequest request) =>
        PostAsync<ExpenseDetails>(InBuilding($"treasury/expenses/{id}/files"), request);

    public Task<ApiResult<ExpenseDetails>> ReverseExpenseAsync(long id, ReverseRecordRequest request, Guid key) =>
        PostOnceAsync<ExpenseDetails>(InBuilding($"treasury/expenses/{id}/reverse"), request, key);

    /// <summary>Other income, the latest date first.</summary>
    public Task<ApiResult<PagedList<OtherIncomeItem>>> ListOtherIncomeAsync(
        long? fiscalYearId, long? blockId, bool? wholeBuilding, int page, int pageSize, CancellationToken cancellationToken = default) =>
        GetAsync<PagedList<OtherIncomeItem>>(
            InBuilding("treasury/other-income") + Query(
                ("fiscalYearId", fiscalYearId), ("blockId", blockId), ("wholeBuilding", wholeBuilding), ("sort", "date"), ("dir", "desc"), ("page", page), ("pageSize", pageSize)),
            cancellationToken);

    public Task<ApiResult<OtherIncomeItem>> GetOtherIncomeAsync(long id, CancellationToken cancellationToken = default) =>
        GetAsync<OtherIncomeItem>(InBuilding($"treasury/other-income/{id}"), cancellationToken);

    public Task<ApiResult<OtherIncomeItem>> RecordOtherIncomeAsync(RecordOtherIncomeRequest request, Guid key) =>
        PostOnceAsync<OtherIncomeItem>(InBuilding("treasury/other-income"), request, key);

    public Task<ApiResult<OtherIncomeItem>> AddOtherIncomeFilesAsync(long id, AddRecordFilesRequest request) =>
        PostAsync<OtherIncomeItem>(InBuilding($"treasury/other-income/{id}/files"), request);

    public Task<ApiResult<OtherIncomeItem>> ReverseOtherIncomeAsync(long id, ReverseRecordRequest request, Guid key) =>
        PostOnceAsync<OtherIncomeItem>(InBuilding($"treasury/other-income/{id}/reverse"), request, key);

    public Task<ApiResult<IReadOnlyList<ManagerAccount>>> ListManagerAccountsAsync(CancellationToken cancellationToken = default) =>
        GetAsync<IReadOnlyList<ManagerAccount>>(InBuilding("treasury/manager-accounts"), cancellationToken);

    public Task<ApiResult<ReimbursementDetails>> ReimburseManagerAsync(ReimburseManagerRequest request, Guid key) =>
        PostOnceAsync<ReimbursementDetails>(InBuilding("treasury/reimbursements"), request, key);

    public Task<ApiResult<ReimbursementDetails>> ReverseReimbursementAsync(long id, ReverseRecordRequest request, Guid key) =>
        PostOnceAsync<ReimbursementDetails>(InBuilding($"treasury/reimbursements/{id}/reverse"), request, key);
}
