using BuildingHub.Contracts.Rules;

namespace BuildingHub.Web.Client.Api;

/// <summary>Decisions and rules of the building entered (R-0006).</summary>
public sealed partial class ApiClient
{
    public Task<ApiResult<IReadOnlyList<DecisionItem>>> ListDecisionsAsync(CancellationToken cancellationToken = default) =>
        GetAsync<IReadOnlyList<DecisionItem>>(InBuilding("decisions"), cancellationToken);

    public Task<ApiResult<DecisionDetails>> GetDecisionAsync(long id, CancellationToken cancellationToken = default) =>
        GetAsync<DecisionDetails>(InBuilding($"decisions/{id}"), cancellationToken);

    public Task<ApiResult<DecisionDetails>> RecordDecisionAsync(RecordDecisionRequest request) => PostAsync<DecisionDetails>(InBuilding("decisions"), request);

    public Task<ApiResult<DecisionDetails>> UpdateDecisionAsync(long id, UpdateDecisionRequest request) =>
        PostAsync<DecisionDetails>(InBuilding($"decisions/{id}/update"), request);

    public Task<ApiResult<DecisionDetails>> AddDecisionFilesAsync(long id, AddDecisionFilesRequest request) =>
        PostAsync<DecisionDetails>(InBuilding($"decisions/{id}/files"), request);

    public Task<ApiResult<RulesInForceResponse>> GetRulesInForceAsync(CancellationToken cancellationToken = default) =>
        GetAsync<RulesInForceResponse>(InBuilding("rules/in-force"), cancellationToken);

    public Task<ApiResult<IReadOnlyList<RuleItem>>> ListRulesAsync(CancellationToken cancellationToken = default) =>
        GetAsync<IReadOnlyList<RuleItem>>(InBuilding("rules"), cancellationToken);

    public Task<ApiResult<RuleItem>> GetRuleAsync(long id, CancellationToken cancellationToken = default) =>
        GetAsync<RuleItem>(InBuilding($"rules/{id}"), cancellationToken);

    public Task<ApiResult<RuleItem>> AddRuleAsync(AddRuleRequest request) => PostAsync<RuleItem>(InBuilding("rules"), request);

    public Task<ApiResult<RuleItem>> AddRuleVersionAsync(long ruleId, SaveRuleVersionRequest request) =>
        PostAsync<RuleItem>(InBuilding($"rules/{ruleId}/versions"), request);

    public Task<ApiResult<RuleItem>> UpdateRuleVersionAsync(long ruleId, long versionId, SaveRuleVersionRequest request) =>
        PostAsync<RuleItem>(InBuilding($"rules/{ruleId}/versions/{versionId}/update"), request);

    /// <summary>Removes a version; a rule goes with its only one. Answers the rules that are left.</summary>
    public Task<ApiResult<IReadOnlyList<RuleItem>>> DeleteRuleVersionAsync(long ruleId, long versionId) =>
        PostAsync<IReadOnlyList<RuleItem>>(InBuilding($"rules/{ruleId}/versions/{versionId}/delete"));

    public Task<ApiResult<RuleItem>> EndRuleAsync(long ruleId, EndRuleRequest request) => PostAsync<RuleItem>(InBuilding($"rules/{ruleId}/end"), request);
}
