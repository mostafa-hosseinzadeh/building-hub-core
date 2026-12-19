using BuildingHub.Api.Access;
using BuildingHub.Application.Support;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Support;

namespace BuildingHub.Api.Endpoints;

/// <summary>Tickets and feedback (R-0024): the manager's tickets in their building, the administrator's ticket desk and
/// feedback list outside any building, and every signed-in user's own feedback.</summary>
internal static class SupportEndpoints
{
    /// <summary>The account's feedback and summary, and the administrator's tickets and feedback.</summary>
    public static RouteGroupBuilder MapSupportEndpoints(this RouteGroupBuilder api)
    {
        MapOwnFeedback(api.MapGroup("/access").WithTags("Support"));
        MapTicketDesk(api.MapGroup("/platform/tickets").WithTags("Platform"));
        MapFeedbackDesk(api.MapGroup("/platform/feedback").WithTags("Platform"));
        return api;
    }

    /// <summary>The active manager's tickets for their building (R-0024 FR-1, FR-2).</summary>
    public static RouteGroupBuilder MapBuildingSupportEndpoints(this RouteGroupBuilder building)
    {
        // Tickets stay open while the subscription is unpaid (R-0026 FR-8, AC-2).
        var tickets = building.MapGroup("/support/tickets").WithTags("Support").WithMetadata(new AllowedWhenUnpaidMetadata());

        tickets.MapGet("/", async (string? state, int? page, int? pageSize, Tickets service, CancellationToken cancellationToken) =>
                Problems.From(await service.ListAsync(state, page, pageSize, cancellationToken)))
            .RequirePolicy(Policies.Management)
            .WithName("ListTickets")
            .Produces<PagedList<TicketSummary>>()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        tickets.MapPost("/", async (OpenTicketRequest request, Tickets service, CancellationToken cancellationToken) =>
                Problems.From(await service.OpenAsync(request, cancellationToken)))
            .RequirePolicy(Policies.Management)
            .WithName("OpenTicket")
            .Produces<TicketDetails>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict);

        tickets.MapGet("/{id:long}", async (long id, Tickets service, CancellationToken cancellationToken) =>
                Problems.From(await service.GetAsync(id, cancellationToken)))
            .RequirePolicy(Policies.Management)
            .WithName("GetTicket")
            .Produces<TicketDetails>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        tickets.MapPost("/{id:long}/messages", async (long id, TicketMessageRequest request, Tickets service, CancellationToken cancellationToken) =>
                Problems.From(await service.ReplyAsync(id, request, cancellationToken)))
            .RequirePolicy(Policies.Management)
            .WithName("ReplyToTicket")
            .Produces<TicketDetails>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        tickets.MapPost("/{id:long}/close", async (long id, Tickets service, CancellationToken cancellationToken) =>
                Problems.From(await service.CloseAsync(id, cancellationToken)))
            .RequirePolicy(Policies.Management)
            .WithName("CloseTicket")
            .Produces<TicketDetails>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        tickets.MapPost("/{id:long}/reopen", async (long id, TicketMessageRequest? request, Tickets service, CancellationToken cancellationToken) =>
                Problems.From(await service.ReopenAsync(id, request, cancellationToken)))
            .RequirePolicy(Policies.Management)
            .WithName("ReopenTicket")
            .Produces<TicketDetails>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        return tickets;
    }

    private static void MapOwnFeedback(RouteGroupBuilder access)
    {
        access.MapGet("/feedback", async (Feedbacks service, CancellationToken cancellationToken) =>
                TypedResults.Ok(await service.ListOwnAsync(cancellationToken)))
            .RequirePolicy(Policies.Authenticated)
            .WithName("ListOwnFeedback")
            .Produces<IReadOnlyList<FeedbackItem>>();

        access.MapPost("/feedback", async (SendFeedbackRequest request, Feedbacks service, CancellationToken cancellationToken) =>
                Problems.From(await service.SendAsync(request, cancellationToken)))
            .RequirePolicy(Policies.Authenticated)
            .WithName("SendFeedback")
            .Produces<FeedbackItem>()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        access.MapGet("/support/summary", async (Tickets service, CancellationToken cancellationToken) =>
                TypedResults.Ok(await service.SummaryAsync(cancellationToken)))
            .RequirePolicy(Policies.Authenticated)
            .WithName("GetSupportSummary")
            .Produces<SupportSummary>();
    }

    private static void MapTicketDesk(RouteGroupBuilder tickets)
    {
        tickets.MapGet("/", async (string? state, string? category, long? buildingId, int? page, int? pageSize, Tickets service, CancellationToken cancellationToken) =>
                Problems.From(await service.ListAllAsync(state, category, buildingId, page, pageSize, cancellationToken)))
            .RequirePolicy(Policies.Administration)
            .WithName("ListAllTickets")
            .Produces<TicketList>()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        tickets.MapGet("/{id:long}", async (long id, Tickets service, CancellationToken cancellationToken) =>
                Problems.From(await service.GetAnyAsync(id, cancellationToken)))
            .RequirePolicy(Policies.Administration)
            .WithName("GetAnyTicket")
            .Produces<TicketDetails>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        tickets.MapPost("/{id:long}/messages", async (long id, TicketMessageRequest request, Tickets service, CancellationToken cancellationToken) =>
                Problems.From(await service.AnswerAsync(id, request, cancellationToken)))
            .RequirePolicy(Policies.Administration)
            .WithName("AnswerTicket")
            .Produces<TicketDetails>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        tickets.MapPost("/{id:long}/resolve", async (long id, TicketMessageRequest? request, Tickets service, CancellationToken cancellationToken) =>
                Problems.From(await service.ResolveAsync(id, request, cancellationToken)))
            .RequirePolicy(Policies.Administration)
            .WithName("ResolveTicket")
            .Produces<TicketDetails>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        // The typed ticket's action (R-0024 FR-3, AC-1): a route change or a manual verification.
        tickets.MapPost("/{id:long}/decision", async (long id, TicketDecisionRequest request, Tickets service, CancellationToken cancellationToken) =>
                Problems.From(await service.DecideAsync(id, request, cancellationToken)))
            .RequirePolicy(Policies.Administration)
            .WithName("DecideTicket")
            .Produces<TicketDetails>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static void MapFeedbackDesk(RouteGroupBuilder feedback)
    {
        feedback.MapGet("/", async (string? kind, bool? answered, int? page, int? pageSize, Feedbacks service, CancellationToken cancellationToken) =>
                Problems.From(await service.ListAllAsync(kind, answered, page, pageSize, cancellationToken)))
            .RequirePolicy(Policies.Administration)
            .WithName("ListAllFeedback")
            .Produces<PagedList<FeedbackAdminItem>>()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        feedback.MapPost("/{id:long}/reply", async (long id, FeedbackReplyRequest request, Feedbacks service, CancellationToken cancellationToken) =>
                Problems.From(await service.ReplyAsync(id, request, cancellationToken)))
            .RequirePolicy(Policies.Administration)
            .WithName("ReplyToFeedback")
            .Produces<FeedbackAdminItem>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
