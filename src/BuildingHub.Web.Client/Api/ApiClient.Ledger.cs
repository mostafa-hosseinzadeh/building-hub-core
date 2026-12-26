using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Ledger;

namespace BuildingHub.Web.Client.Api;

/// <summary>The ledger of the building entered (R-0007): its accounts, fiscal years, journal and trial balance, and the start of the books (R-0032).</summary>
public sealed partial class ApiClient
{
    /// <summary>The chart with the balances of a year; the current one when <paramref name="fiscalYearId"/> is null.</summary>
    public Task<ApiResult<AccountsResponse>> ListAccountsAsync(long? fiscalYearId, CancellationToken cancellationToken = default) =>
        GetAsync<AccountsResponse>(InBuilding("ledger/accounts") + Query(("fiscalYearId", fiscalYearId)), cancellationToken);

    public Task<ApiResult<AccountItem>> AddAccountAsync(AddAccountRequest request) => PostAsync<AccountItem>(InBuilding("ledger/accounts"), request);

    public Task<ApiResult<AccountItem>> RenameAccountAsync(long id, RenameAccountRequest request) =>
        PostAsync<AccountItem>(InBuilding($"ledger/accounts/{id}/rename"), request);

    public Task<ApiResult<AccountItem>> DeactivateAccountAsync(long id) => PostAsync<AccountItem>(InBuilding($"ledger/accounts/{id}/deactivate"));

    public Task<ApiResult<AccountItem>> ActivateAccountAsync(long id) => PostAsync<AccountItem>(InBuilding($"ledger/accounts/{id}/activate"));

    public Task<ApiResult<FiscalYearsResponse>> ListFiscalYearsAsync(CancellationToken cancellationToken = default) =>
        GetAsync<FiscalYearsResponse>(InBuilding("ledger/fiscal-years"), cancellationToken);

    public Task<ApiResult<FiscalYearClosingResponse>> CloseFiscalYearAsync(long id, CloseFiscalYearRequest request, Guid key) =>
        PostOnceAsync<FiscalYearClosingResponse>(InBuilding($"ledger/fiscal-years/{id}/close"), request, key);

    public Task<ApiResult<FiscalYearClosingResponse>> ReopenFiscalYearAsync(long id, ReopenFiscalYearRequest request, Guid key) =>
        PostOnceAsync<FiscalYearClosingResponse>(InBuilding($"ledger/fiscal-years/{id}/reopen"), request, key);

    public Task<ApiResult<FiscalYearsResponse>> ChangeFiscalYearStartAsync(ChangeFiscalYearStartRequest request) =>
        PostAsync<FiscalYearsResponse>(InBuilding("ledger/fiscal-years/start"), request);

    public Task<ApiResult<FiscalYearsResponse>> CancelFiscalYearStartChangeAsync() =>
        PostAsync<FiscalYearsResponse>(InBuilding("ledger/fiscal-years/start/cancel"));

    public Task<ApiResult<PagedList<JournalEntryItem>>> ListEntriesAsync(
        long? fiscalYearId, JournalEntryKind? kind, FundCode? fund, string? account, string? search, int page, int pageSize,
        long? blockId = null, bool? wholeBuilding = null, CancellationToken cancellationToken = default) =>
        GetAsync<PagedList<JournalEntryItem>>(
            InBuilding("ledger/entries") + Query(
                ("fiscalYearId", fiscalYearId), ("kind", kind?.ToString()), ("fund", fund?.ToString()), ("account", account), ("search", search),
                ("blockId", blockId), ("wholeBuilding", wholeBuilding), ("page", page), ("pageSize", pageSize)),
            cancellationToken);

    public Task<ApiResult<JournalEntryDetails>> GetEntryAsync(long id, CancellationToken cancellationToken = default) =>
        GetAsync<JournalEntryDetails>(InBuilding($"ledger/entries/{id}"), cancellationToken);

    public Task<ApiResult<JournalEntryDetails>> PostAdjustingEntryAsync(PostAdjustingEntryRequest request, Guid key) =>
        PostOnceAsync<JournalEntryDetails>(InBuilding("ledger/entries"), request, key);

    public Task<ApiResult<JournalEntryDetails>> ReverseEntryAsync(long id, ReverseEntryRequest request, Guid key) =>
        PostOnceAsync<JournalEntryDetails>(InBuilding($"ledger/entries/{id}/reverse"), request, key);

    public Task<ApiResult<TrialBalanceResponse>> GetTrialBalanceAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default) =>
        GetAsync<TrialBalanceResponse>(InBuilding("ledger/trial-balance") + Query(("from", from), ("to", to)), cancellationToken);

    public Task<ApiResult<OpeningBalancesResponse>> GetOpeningBalancesAsync(CancellationToken cancellationToken = default) =>
        GetAsync<OpeningBalancesResponse>(InBuilding("ledger/opening-balances"), cancellationToken);

    /// <summary>What the user owed, or had paid in advance, when the books started.</summary>
    public Task<ApiResult<OwnOpeningBalances>> GetOwnOpeningBalancesAsync(CancellationToken cancellationToken = default) =>
        GetAsync<OwnOpeningBalances>(InBuilding("ledger/opening-balances/own"), cancellationToken);

    public Task<ApiResult<OpeningBalancesResponse>> SaveOpeningBalancesAsync(OpeningFigures figures) =>
        PostAsync<OpeningBalancesResponse>(InBuilding("ledger/opening-balances/draft"), figures);

    public Task<ApiResult<OpeningBalancesResponse>> ConfirmOpeningBalancesAsync(ConfirmOpeningBalancesRequest request, Guid key) =>
        PostOnceAsync<OpeningBalancesResponse>(InBuilding("ledger/opening-balances/confirm"), request, key);

    public Task<ApiResult<OpeningBalancesResponse>> CorrectOpeningBalancesAsync(CorrectOpeningBalancesRequest request, Guid key) =>
        PostOnceAsync<OpeningBalancesResponse>(InBuilding("ledger/opening-balances/correct"), request, key);
}
