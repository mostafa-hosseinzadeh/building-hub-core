using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Common;

namespace BuildingHub.Web.Client.Api;

/// <summary>Session, own account, password recovery, users and role assignments (R-0003, R-0004).</summary>
public sealed partial class ApiClient
{
    /// <summary>Reads the session and keeps its antiforgery token for the following POSTs.</summary>
    public async Task<ApiResult<SessionResponse>> GetSessionAsync(CancellationToken cancellationToken = default)
    {
        var result = await GetAsync<SessionResponse>("access/session", cancellationToken);
        if (result.Value is { } session)
        {
            AntiforgeryToken = session.AntiforgeryToken;
        }

        return result;
    }

    public Task<ApiResult<LoginResponse>> LoginAsync(LoginRequest request) => PostAsync<LoginResponse>("access/session/login", request);

    public Task<ApiResult<LoginResponse>> TotpLoginAsync(TotpLoginRequest request) => PostAsync<LoginResponse>("access/session/totp", request);

    public Task<ApiResult<NoContent>> LogoutAsync() => PostAsync<NoContent>("access/session/logout");

    public Task<ApiResult<TotpSetupResponse>> SetUpTotpAsync() => PostAsync<TotpSetupResponse>("access/account/totp/setup");

    public Task<ApiResult<TotpEnableResponse>> EnableTotpAsync(TotpEnableRequest request) =>
        PostAsync<TotpEnableResponse>("access/account/totp/enable", request);

    public Task<ApiResult<UserPreferences>> SavePreferencesAsync(UserPreferences request) =>
        PostAsync<UserPreferences>("access/account/preferences", request);

    public Task<ApiResult<NoContent>> ChangePasswordAsync(ChangePasswordRequest request) =>
        PostAsync<NoContent>("access/account/password", request);

    public Task<ApiResult<NoContent>> ForgotPasswordAsync(ForgotPasswordRequest request) =>
        PostAsync<NoContent>("access/password/forgot", request);

    public Task<ApiResult<NoContent>> ResetPasswordAsync(ResetPasswordRequest request) =>
        PostAsync<NoContent>("access/password/reset", request);

    public Task<ApiResult<NoContent>> RedeemCodeAsync(RedeemCodeRequest request) =>
        PostAsync<NoContent>("access/password/redeem", request);

    public Task<ApiResult<BuildingSessionResponse>> GetBuildingSessionAsync(CancellationToken cancellationToken = default) =>
        GetAsync<BuildingSessionResponse>(InBuilding("access/session"), cancellationToken);

    public Task<ApiResult<PagedList<UserSummary>>> ListUsersAsync(string? search, int page, int pageSize, CancellationToken cancellationToken = default) =>
        GetAsync<PagedList<UserSummary>>("access/users" + Query(("search", search), ("page", page), ("pageSize", pageSize)), cancellationToken);

    public Task<ApiResult<UserSummary>> GetUserAsync(long id, CancellationToken cancellationToken = default) =>
        GetAsync<UserSummary>($"access/users/{id}", cancellationToken);

    public Task<ApiResult<IssuedCodeResponse>> CreateUserAsync(CreateUserRequest request) =>
        PostAsync<IssuedCodeResponse>("access/users", request);

    public Task<ApiResult<IssuedCodeResponse>> IssueInvitationAsync(long userId) =>
        PostAsync<IssuedCodeResponse>($"access/users/{userId}/invitation");

    public Task<ApiResult<IssuedCodeResponse>> IssueResetCodeAsync(long userId) =>
        PostAsync<IssuedCodeResponse>($"access/users/{userId}/reset-code");

    public Task<ApiResult<UserSummary>> ChangePhoneAsync(long userId, ChangePhoneRequest request) =>
        PostAsync<UserSummary>($"access/users/{userId}/phone", request);

    public Task<ApiResult<IReadOnlyList<RoleAssignmentItem>>> ListRoleAssignmentsAsync(long? userId, CancellationToken cancellationToken = default) =>
        GetAsync<IReadOnlyList<RoleAssignmentItem>>("access/role-assignments" + Query(("userId", userId)), cancellationToken);

    public Task<ApiResult<RoleAssignmentItem>> AssignRoleAsync(AssignRoleRequest request) =>
        PostAsync<RoleAssignmentItem>("access/role-assignments", request);

    public Task<ApiResult<RoleAssignmentItem>> EndRoleAssignmentAsync(long id, EndRoleAssignmentRequest request) =>
        PostAsync<RoleAssignmentItem>($"access/role-assignments/{id}/end", request);
}
