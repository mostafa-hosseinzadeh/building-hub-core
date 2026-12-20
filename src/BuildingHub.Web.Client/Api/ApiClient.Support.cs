using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Support;

namespace BuildingHub.Web.Client.Api;

/// <summary>Tickets and feedback (R-0024): the manager's tickets in the building entered, the administrator's ticket
/// desk and feedback list, and every user's own feedback and support summary.</summary>
public sealed partial class ApiClient
{
    public Task<ApiResult<PagedList<TicketSummary>>> ListTicketsAsync(string? state, int page, int pageSize, CancellationToken cancellationToken = default) =>
        GetAsync<PagedList<TicketSummary>>(InBuilding("support/tickets") + Query(("state", state), ("page", page), ("pageSize", pageSize)), cancellationToken);

    public Task<ApiResult<TicketDetails>> OpenTicketAsync(OpenTicketRequest request) => PostAsync<TicketDetails>(InBuilding("support/tickets"), request);

    public Task<ApiResult<TicketDetails>> GetTicketAsync(long id, CancellationToken cancellationToken = default) =>
        GetAsync<TicketDetails>(InBuilding($"support/tickets/{id}"), cancellationToken);

    public Task<ApiResult<TicketDetails>> ReplyToTicketAsync(long id, TicketMessageRequest request) =>
        PostAsync<TicketDetails>(InBuilding($"support/tickets/{id}/messages"), request);

    public Task<ApiResult<TicketDetails>> CloseTicketAsync(long id) => PostAsync<TicketDetails>(InBuilding($"support/tickets/{id}/close"));

    public Task<ApiResult<TicketDetails>> ReopenTicketAsync(long id, TicketMessageRequest request) =>
        PostAsync<TicketDetails>(InBuilding($"support/tickets/{id}/reopen"), request);

    public Task<ApiResult<TicketList>> ListAllTicketsAsync(
        string? state, TicketCategory? category, long? buildingId, int page, int pageSize, CancellationToken cancellationToken = default) =>
        GetAsync<TicketList>(
            "platform/tickets" + Query(("state", state), ("category", category?.ToString()), ("buildingId", buildingId), ("page", page), ("pageSize", pageSize)),
            cancellationToken);

    public Task<ApiResult<TicketDetails>> GetAnyTicketAsync(long id, CancellationToken cancellationToken = default) =>
        GetAsync<TicketDetails>($"platform/tickets/{id}", cancellationToken);

    public Task<ApiResult<TicketDetails>> AnswerTicketAsync(long id, TicketMessageRequest request) =>
        PostAsync<TicketDetails>($"platform/tickets/{id}/messages", request);

    public Task<ApiResult<TicketDetails>> ResolveTicketAsync(long id, TicketMessageRequest request) =>
        PostAsync<TicketDetails>($"platform/tickets/{id}/resolve", request);

    public Task<ApiResult<TicketDetails>> DecideTicketAsync(long id, TicketDecisionRequest request) =>
        PostAsync<TicketDetails>($"platform/tickets/{id}/decision", request);

    public Task<ApiResult<IReadOnlyList<FeedbackItem>>> ListOwnFeedbackAsync(CancellationToken cancellationToken = default) =>
        GetAsync<IReadOnlyList<FeedbackItem>>("access/feedback", cancellationToken);

    public Task<ApiResult<FeedbackItem>> SendFeedbackAsync(SendFeedbackRequest request) => PostAsync<FeedbackItem>("access/feedback", request);

    public Task<ApiResult<SupportSummary>> GetSupportSummaryAsync(CancellationToken cancellationToken = default) =>
        GetAsync<SupportSummary>("access/support/summary", cancellationToken);

    public Task<ApiResult<PagedList<FeedbackAdminItem>>> ListAllFeedbackAsync(
        FeedbackKind? kind, bool? answered, int page, int pageSize, CancellationToken cancellationToken = default) =>
        GetAsync<PagedList<FeedbackAdminItem>>(
            "platform/feedback" + Query(("kind", kind?.ToString()), ("answered", answered), ("page", page), ("pageSize", pageSize)),
            cancellationToken);

    public Task<ApiResult<FeedbackAdminItem>> ReplyToFeedbackAsync(long id, FeedbackReplyRequest request) =>
        PostAsync<FeedbackAdminItem>($"platform/feedback/{id}/reply", request);
}
