using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Messaging;
using BuildingHub.Contracts.Tenancy;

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

    /// <summary>Asks for this sign-in to be approved in the bot instead of entering a code (R-0021 FR-16).</summary>
    public Task<ApiResult<ApprovalResponse>> RequestSignInApprovalAsync() => PostAsync<ApprovalResponse>("access/session/approvals");

    public Task<ApiResult<ApprovalResponse>> GetSignInApprovalAsync(long id, CancellationToken cancellationToken = default) =>
        GetAsync<ApprovalResponse>($"access/session/approvals/{id}", cancellationToken);

    public Task<ApiResult<LoginResponse>> CompleteSignInApprovalAsync(long id) => PostAsync<LoginResponse>($"access/session/approvals/{id}/complete");

    /// <summary>Asks for an action in the building entered to be approved in the bot.</summary>
    public Task<ApiResult<ApprovalResponse>> RequestApprovalAsync(RequestApprovalRequest request) =>
        PostAsync<ApprovalResponse>(InBuilding("access/approvals"), request);

    public Task<ApiResult<ApprovalResponse>> GetApprovalAsync(long id, CancellationToken cancellationToken = default) =>
        GetAsync<ApprovalResponse>(InBuilding($"access/approvals/{id}"), cancellationToken);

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

    public Task<ApiResult<LoginResponse>> SignInWithLinkAsync(SignInLinkRequest request) =>
        PostAsync<LoginResponse>("access/links/sign-in", request);

    public Task<ApiResult<NoContent>> ResetPasswordWithLinkAsync(ResetLinkRequest request) =>
        PostAsync<NoContent>("access/links/reset", request);

    public Task<ApiResult<ConnectLinkResponse>> CreateConnectLinkAsync() =>
        PostAsync<ConnectLinkResponse>("access/account/connect-link");

    public Task<ApiResult<ConnectLinkResponse>> CreateMergeLinkAsync() =>
        PostAsync<ConnectLinkResponse>("access/account/merge-link");

    public Task<ApiResult<BuildingAllowanceResponse>> GetBuildingAllowanceAsync(CancellationToken cancellationToken = default) =>
        GetAsync<BuildingAllowanceResponse>("access/buildings/allowance", cancellationToken);

    public Task<ApiResult<NewBuildingResponse>> CreateBuildingAsync(BuildingSetup request) =>
        PostAsync<NewBuildingResponse>("access/buildings", request);

    public Task<ApiResult<IReadOnlyList<PersonMergeItem>>> ListPersonMergesAsync(PersonMergeStatus? status, CancellationToken cancellationToken = default) =>
        GetAsync<IReadOnlyList<PersonMergeItem>>("access/person-merges" + Query(("status", status?.ToString())), cancellationToken);

    public Task<ApiResult<NoContent>> DecidePersonMergeAsync(long id, bool approve) =>
        PostAsync<NoContent>($"access/person-merges/{id}/{(approve ? "approve" : "refuse")}");

    public Task<ApiResult<UserSummary>> SetBuildingLimitAsync(long userId, BuildingLimitRequest request) =>
        PostAsync<UserSummary>($"access/users/{userId}/building-limit", request);

    public Task<ApiResult<IReadOnlyList<InvitationItem>>> ListInvitationsAsync(CancellationToken cancellationToken = default) =>
        GetAsync<IReadOnlyList<InvitationItem>>("access/invitations", cancellationToken);

    public Task<ApiResult<AcceptInvitationResponse>> AcceptInvitationAsync(long partyId) =>
        PostAsync<AcceptInvitationResponse>($"access/invitations/{partyId}/accept");

    public Task<ApiResult<NoContent>> DeclineInvitationAsync(long partyId) =>
        PostAsync<NoContent>($"access/invitations/{partyId}/decline");

    public Task<ApiResult<BuildingSessionResponse>> GetBuildingSessionAsync(CancellationToken cancellationToken = default) =>
        GetAsync<BuildingSessionResponse>(InBuilding("access/session"), cancellationToken);

    public Task<ApiResult<PagedList<UserSummary>>> ListUsersAsync(string? search, int page, int pageSize, CancellationToken cancellationToken = default) =>
        GetAsync<PagedList<UserSummary>>("access/users" + Query(("search", search), ("page", page), ("pageSize", pageSize)), cancellationToken);

    public Task<ApiResult<UserSummary>> GetUserAsync(long id, CancellationToken cancellationToken = default) =>
        GetAsync<UserSummary>($"access/users/{id}", cancellationToken);

    public Task<ApiResult<VerifiedPersonResponse>> VerifyManuallyAsync(ManualVerificationRequest request) =>
        PostAsync<VerifiedPersonResponse>("access/persons/verify", request);

    public Task<ApiResult<IssuedCodeResponse>> IssueResetCodeAsync(long userId) =>
        PostAsync<IssuedCodeResponse>($"access/users/{userId}/reset-code");

    public Task<ApiResult<IReadOnlyList<RoleAssignmentItem>>> ListRoleAssignmentsAsync(long? userId, CancellationToken cancellationToken = default) =>
        GetAsync<IReadOnlyList<RoleAssignmentItem>>("access/role-assignments" + Query(("userId", userId)), cancellationToken);

    public Task<ApiResult<RoleAssignmentItem>> AssignRoleAsync(AssignRoleRequest request) =>
        PostAsync<RoleAssignmentItem>("access/role-assignments", request);

    public Task<ApiResult<RoleAssignmentItem>> EndRoleAssignmentAsync(long id, EndRoleAssignmentRequest request) =>
        PostAsync<RoleAssignmentItem>($"access/role-assignments/{id}/end", request);
}
