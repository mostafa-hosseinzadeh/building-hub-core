using BuildingHub.Application.Access;
using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Application.Files;
using BuildingHub.Application.Tenancy;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Support;
using BuildingHub.Contracts.Tenancy;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Identity;
using BuildingHub.Domain.People;
using BuildingHub.Domain.Support;
using BuildingHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Category = BuildingHub.Domain.Support.TicketCategory;
using Decision = BuildingHub.Domain.Support.TicketDecision;
using State = BuildingHub.Domain.Support.TicketState;

namespace BuildingHub.Application.Support;

/// <summary>
/// Tickets from managers to the administrator (R-0024 FR-1 to FR-4, FR-7; step T.4). The manager works in the building
/// of the request: opens, lists, reads, replies, closes and reopens within 14 days. The administrator works outside any
/// building, reads every building's tickets with filters and the age of the oldest unanswered one, replies, resolves,
/// and takes a typed ticket's action from the ticket: a route change (R-0023 FR-4) or a manual verification of a
/// building record's mobile (ADR 0021 point 2). Every step is audited in the building's chain; a manual verification
/// also in the platform's, as on its own. Each step tells the other side (<see cref="SupportNotices"/>).
/// </summary>
public sealed class Tickets(
    IAppDb db,
    IUserAccounts users,
    AuditLog audit,
    TenantScope scope,
    IRequestContext request,
    BuildingRoutes routes,
    ManualVerification verification,
    SupportNotices notices,
    StoredFiles files,
    TimeProvider clock)
{
    /// <summary>The <c>state</c> filter meaning open or waiting for the administrator.</summary>
    public const string Unanswered = "unanswered";

    /// <summary>The <c>state</c> filter meaning not resolved or closed.</summary>
    public const string Active = "active";

    // The manager's side, in the building of the request.

    public async Task<Result<PagedList<TicketSummary>>> ListAsync(string? state, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var query = ListQuery.Parse(null, null, page, pageSize);
        var states = ParseStates(state);
        if (!query.IsSuccess || !states.IsSuccess)
        {
            return Result.Failure<PagedList<TicketSummary>>([.. query.Errors, .. states.Errors]);
        }

        var tickets = Filter(db.Tickets.AsNoTracking(), states.Value);
        var total = await tickets.CountAsync(cancellationToken);
        var items = await tickets.OrderByDescending(t => t.LastActivityAt).ThenByDescending(t => t.Id)
            .Skip(query.Value.Skip).Take(query.Value.PageSize).ToListAsync(cancellationToken);
        var buildings = await BuildingsAsync([.. items.Select(t => t.TenantId)], cancellationToken);
        return new PagedList<TicketSummary>([.. items.Select(t => Summary(t, buildings, administrator: false))], query.Value.Page, query.Value.PageSize, total);
    }

    public async Task<Result<TicketDetails>> OpenAsync(OpenTicketRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (!Enum.IsDefined(input.Category))
        {
            return new DomainError(TextRules.InvalidFormat, "category");
        }

        var userId = request.UserId!.Value;
        var tenantId = scope.TenantId!.Value;
        var category = (Category)(int)input.Category;
        var errors = new List<DomainError>();
        string? route = null;
        long? partyId = null;
        string? mobile = null;
        if (category == Category.RouteChange)
        {
            var current = await db.Tenants.AsNoTracking().Where(t => t.Id == tenantId).Select(t => t.Route).SingleAsync(cancellationToken);
            var checkedRoute = await BuildingRoutes.CheckChangeAsync(db, tenantId, current, input.Route, cancellationToken);
            if (checkedRoute.IsSuccess)
            {
                route = checkedRoute.Value;
            }
            else
            {
                errors.AddRange(checkedRoute.Errors);
            }
        }
        else if (category == Category.ManualVerification && input.PartyId is { } id)
        {
            var party = await db.Parties.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, cancellationToken);
            if (party is null)
            {
                errors.Add(new DomainError(PeopleErrors.UnknownReference, "partyId"));
            }
            else if (party.Kind != PartyKind.Real || party.Mobile is null || party.PersonId is not null)
            {
                return new DomainError(MembershipErrors.NotInvitable);
            }
            else if (await db.VerifiedPersons.AnyAsync(p => p.Mobile == party.Mobile, cancellationToken))
            {
                return new DomainError(IdentityErrors.MobileAlreadyVerified);
            }
            else
            {
                partyId = party.Id;
                mobile = party.Mobile;
            }
        }

        var now = clock.GetUtcNow();
        var check = Ticket.Open(category, input.Subject, userId, now, route, partyId, mobile);
        errors.AddRange(check.Errors.Where(e => !errors.Any(f => f.Field == e.Field)));
        TextRules.RequiredText(input.Message, TicketMessage.BodyMaxLength, "message", errors);
        if (errors.Count > 0)
        {
            return Result.Failure<TicketDetails>(errors);
        }

        Task<Result<TicketDetails>> OpenInTransactionAsync() => db.InTransactionAsync<TicketDetails>(
            async token =>
            {
                notices.Reset();
                var ticket = Ticket.Open(category, input.Subject, userId, now, route, partyId, mobile).Value;
                db.Tickets.Add(ticket);
                await db.SaveAsync(token);
                var attached = await AddMessageAsync(TicketMessage.Write(ticket.Id, userId, false, input.Message, now).Value, input.FileIds, token);
                if (!attached.IsSuccess)
                {
                    return Result.Failure<TicketDetails>(attached.Errors);
                }

                audit.Record("support.ticket_opened", nameof(Ticket), ticket.Id, new { Category = ticket.Category.ToString(), Route = ticket.RequestedRoute, ticket.PartyId, FileIds = attached.Value });
                await NotifyAsync(ticket, byAdministrator: false, "TicketOpened", token);
                await db.SaveAsync(token);
                return await DetailsAsync(ticket, administrator: false, token);
            },
            cancellationToken);
        try
        {
            return await AfterAsync(await OpenInTransactionAsync(), cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another record took one of the files at the same moment.
            notices.Reset();
            return new DomainError(Contracts.Errors.ErrorCodes.Conflict);
        }
    }

    /// <summary>A ticket of the building, which the manager has now read.</summary>
    public async Task<Result<TicketDetails>> GetAsync(long id, CancellationToken cancellationToken)
    {
        var ticket = await db.Tickets.SingleOrDefaultAsync(t => t.Id == id, cancellationToken);
        if (ticket is null)
        {
            return new DomainError(Contracts.Errors.ErrorCodes.NotFound);
        }

        if (ticket.MarkRead(byAdministrator: false))
        {
            await db.SaveAsync(cancellationToken);
        }

        return await DetailsAsync(ticket, administrator: false, cancellationToken);
    }

    public Task<Result<TicketDetails>> ReplyAsync(long id, TicketMessageRequest input, CancellationToken cancellationToken) =>
        ActAsync(id, false, (t, now) => t.Reply(false, now), input, true, "support.ticket_replied", "TicketRepliedByManager", cancellationToken);

    public Task<Result<TicketDetails>> CloseAsync(long id, CancellationToken cancellationToken) =>
        ActAsync(id, false, (t, now) => t.Close(now), null, false, "support.ticket_closed", "TicketClosed", cancellationToken);

    public Task<Result<TicketDetails>> ReopenAsync(long id, TicketMessageRequest? input, CancellationToken cancellationToken) =>
        ActAsync(id, false, (t, now) => t.Reopen(now), input, false, "support.ticket_reopened", "TicketReopened", cancellationToken);

    // The administrator's side, outside any building.

    /// <summary>Every building's tickets (R-0024 FR-4), filtered by state, category and building, with since when the
    /// oldest unanswered ticket has waited.</summary>
    public async Task<Result<TicketList>> ListAllAsync(string? state, string? category, long? buildingId, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var query = ListQuery.Parse(null, null, page, pageSize);
        var states = ParseStates(state);
        var errors = new List<DomainError>([.. query.Errors, .. states.Errors]);
        Category? wanted = null;
        if (category is not null)
        {
            if (Enum.TryParse<Category>(category, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed) && !char.IsAsciiDigit(category[0]))
            {
                wanted = parsed;
            }
            else
            {
                errors.Add(new DomainError(TextRules.InvalidFormat, "category"));
            }
        }

        if (errors.Count > 0)
        {
            return Result.Failure<TicketList>(errors);
        }

        var all = db.Tickets.IgnoreQueryFilters().AsNoTracking();
        var tickets = Filter(all, states.Value);
        if (wanted is { } c)
        {
            tickets = tickets.Where(t => t.Category == c);
        }

        if (buildingId is { } building)
        {
            tickets = tickets.Where(t => t.TenantId == building);
        }

        var total = await tickets.CountAsync(cancellationToken);
        var items = await tickets.OrderByDescending(t => t.LastActivityAt).ThenByDescending(t => t.Id)
            .Skip(query.Value.Skip).Take(query.Value.PageSize).ToListAsync(cancellationToken);
        var oldest = await all.Where(t => t.WaitingSince != null).MinAsync(t => t.WaitingSince, cancellationToken);
        var buildings = await BuildingsAsync([.. items.Select(t => t.TenantId)], cancellationToken);
        return new TicketList([.. items.Select(t => Summary(t, buildings, administrator: true))], query.Value.Page, query.Value.PageSize, total, oldest);
    }

    /// <summary>A ticket of any building, which the administrator has now read.</summary>
    public async Task<Result<TicketDetails>> GetAnyAsync(long id, CancellationToken cancellationToken)
    {
        var ticket = await db.Tickets.IgnoreQueryFilters().SingleOrDefaultAsync(t => t.Id == id, cancellationToken);
        if (ticket is null)
        {
            return new DomainError(Contracts.Errors.ErrorCodes.NotFound);
        }

        using (scope.Visit(ticket.TenantId))
        {
            if (ticket.MarkRead(byAdministrator: true))
            {
                await db.SaveAsync(cancellationToken);
            }

            return await DetailsAsync(ticket, administrator: true, cancellationToken);
        }
    }

    public Task<Result<TicketDetails>> AnswerAsync(long id, TicketMessageRequest input, CancellationToken cancellationToken) =>
        ActAsync(id, true, (t, now) => t.Reply(true, now), input, true, "support.ticket_replied", "TicketRepliedByAdministrator", cancellationToken);

    public Task<Result<TicketDetails>> ResolveAsync(long id, TicketMessageRequest? input, CancellationToken cancellationToken) =>
        ActAsync(id, true, (t, now) => t.Resolve(now), input, false, "support.ticket_resolved", "TicketResolved", cancellationToken);

    /// <summary>Approves or refuses a typed ticket's action (R-0024 FR-3, AC-1). An approved route change changes the
    /// route, keeps the old one redirecting and resolves the ticket in one transaction; an approved manual verification
    /// creates the verified person and their account, with the message as the audited reason. A refusal needs a
    /// message. Either resolves the ticket.</summary>
    public async Task<Result<TicketDetails>> DecideAsync(long id, TicketDecisionRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (!Enum.IsDefined(input.Decision))
        {
            return new DomainError(TextRules.InvalidFormat, "decision");
        }

        var decision = (Decision)(int)input.Decision;
        try
        {
            var decided = await db.InTransactionAsync<TicketDetails>(token => DecideInTransactionAsync(id, decision, input.Message, token), cancellationToken);
            return await AfterAsync(decided, cancellationToken);
        }
        catch (DbUpdateException e) when (BuildingRoutes.IsRouteTaken(db, e))
        {
            notices.Reset();
            return new DomainError(TenantErrors.RouteTaken, "route");
        }
        catch (DbUpdateException e) when (db.IsUniqueViolation(e, ManualVerification.MobileIndex))
        {
            notices.Reset();
            return new DomainError(IdentityErrors.MobileAlreadyVerified);
        }
        catch (DbUpdateConcurrencyException)
        {
            notices.Reset();
            return new DomainError(Contracts.Errors.ErrorCodes.Conflict);
        }
    }

    /// <summary>What waits for the signed-in user (R-0024 FR-7): unread tickets of the buildings they manage and unseen
    /// feedback replies; for the administrator also unread tickets of every building and feedback without a reply.</summary>
    public async Task<SupportSummary> SummaryAsync(CancellationToken cancellationToken)
    {
        var userId = request.UserId!.Value;
        var managed = db.ManagementTerms.IgnoreQueryFilters().Where(t => t.UserId == userId && t.EndedAt == null).Select(t => t.TenantId);
        var tickets = db.Tickets.IgnoreQueryFilters().AsNoTracking();
        var unread = await tickets.CountAsync(t => t.UnreadByManager && managed.Contains(t.TenantId), cancellationToken);
        var replies = await db.Feedback.AsNoTracking().CountAsync(f => f.UserId == userId && f.ReplyUnread, cancellationToken);
        if (!request.Roles.Contains(Domain.Access.Role.Administrator))
        {
            return new SupportSummary(unread, replies, null, null);
        }

        return new SupportSummary(
            unread,
            replies,
            await tickets.CountAsync(t => t.UnreadByAdministrator, cancellationToken),
            await db.Feedback.AsNoTracking().CountAsync(f => f.Reply == null, cancellationToken));
    }

    private async Task<Result<TicketDetails>> DecideInTransactionAsync(long id, Decision decision, string? message, CancellationToken token)
    {
        notices.Reset();
        var ticket = await db.Tickets.IgnoreQueryFilters().SingleOrDefaultAsync(t => t.Id == id, token);
        if (ticket is null)
        {
            return new DomainError(Contracts.Errors.ErrorCodes.NotFound);
        }

        if (!ticket.IsActive)
        {
            return new DomainError(SupportErrors.TicketNotOpen);
        }

        if (!ticket.IsTyped || ticket.Decision == Decision.Approved)
        {
            return new DomainError(SupportErrors.ActionNotAvailable);
        }

        var userId = request.UserId!.Value;
        var now = clock.GetUtcNow();
        var needsMessage = decision == Decision.Refused || ticket.Category == Category.ManualVerification;
        TicketMessage? written = null;
        if (needsMessage || !string.IsNullOrWhiteSpace(message))
        {
            var write = TicketMessage.Write(ticket.Id, userId, true, message, now);
            if (!write.IsSuccess)
            {
                return Result.Failure<TicketDetails>(write.Errors);
            }

            written = write.Value;
        }

        long? personId = null;
        if (decision == Decision.Approved && ticket.Category == Category.ManualVerification)
        {
            // Outside the building, so that the verification joins the platform's chain as on its own.
            var party = await db.Parties.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(p => p.TenantId == ticket.TenantId && p.Id == ticket.PartyId, token);
            if (party?.FirstName is null || party.LastName is null || ticket.Mobile is null)
            {
                return new DomainError(SupportErrors.ActionNotAvailable);
            }

            var verified = await verification.VerifyInTransactionAsync(new ManualVerificationRequest(ticket.Mobile, party.FirstName, party.LastName, null, message!), token);
            if (!verified.IsSuccess)
            {
                return Result.Failure<TicketDetails>([.. verified.Errors.Select(e => e.Field == "reason" ? e with { Field = "message" } : e)]);
            }

            personId = verified.Value.Id;
        }

        using (scope.Visit(ticket.TenantId))
        {
            if (decision == Decision.Approved && ticket.Category == Category.RouteChange)
            {
                var tenant = await db.Tenants.SingleAsync(t => t.Id == ticket.TenantId, token);
                var changed = await routes.ChangeInScopeAsync(tenant, ticket.RequestedRoute, token);
                if (!changed.IsSuccess)
                {
                    return Result.Failure<TicketDetails>(changed.Errors);
                }
            }

            ticket.Decide(decision, userId, now);
            if (written is not null)
            {
                db.TicketMessages.Add(written);
            }

            ticket.MarkRead(byAdministrator: true);
            audit.Record(
                decision == Decision.Approved ? "support.ticket_approved" : "support.ticket_refused",
                nameof(Ticket),
                ticket.Id,
                new { Category = ticket.Category.ToString(), Route = ticket.RequestedRoute, ticket.PartyId, PersonId = personId });
            await NotifyAsync(ticket, byAdministrator: true, decision == Decision.Approved ? "TicketApproved" : "TicketRefused", token);
            await db.SaveAsync(token);
            return await DetailsAsync(ticket, administrator: true, token);
        }
    }

    /// <summary>One step of either side on an existing ticket, with an optional or required message, audited and told
    /// to the other side. The administrator's steps work in the ticket's building for the save.</summary>
    private async Task<Result<TicketDetails>> ActAsync(
        long id,
        bool byAdministrator,
        Func<Ticket, DateTimeOffset, Result<bool>> change,
        TicketMessageRequest? input,
        bool messageRequired,
        string action,
        string notice,
        CancellationToken cancellationToken)
    {
        var userId = request.UserId!.Value;
        Result<TicketDetails> result;
        try
        {
            result = await db.InTransactionAsync<TicketDetails>(token => ActInTransactionAsync(id, byAdministrator, userId, change, input, messageRequired, action, notice, token), cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // The other side, or another administrator, changed the ticket at the same moment.
            notices.Reset();
            return new DomainError(Contracts.Errors.ErrorCodes.Conflict);
        }

        return await AfterAsync(result, cancellationToken);
    }

    private async Task<Result<TicketDetails>> ActInTransactionAsync(
        long id,
        bool byAdministrator,
        long userId,
        Func<Ticket, DateTimeOffset, Result<bool>> change,
        TicketMessageRequest? input,
        bool messageRequired,
        string action,
        string notice,
        CancellationToken token)
    {
        notices.Reset();
        var tickets = byAdministrator ? db.Tickets.IgnoreQueryFilters() : db.Tickets;
        var ticket = await tickets.SingleOrDefaultAsync(t => t.Id == id, token);
        if (ticket is null)
        {
            return new DomainError(Contracts.Errors.ErrorCodes.NotFound);
        }

        using var visit = byAdministrator ? scope.Visit(ticket.TenantId) : null;
        var now = clock.GetUtcNow();
        TicketMessage? written = null;
        if (messageRequired || !string.IsNullOrWhiteSpace(input?.Message) || input?.FileIds is { Count: > 0 })
        {
            var write = TicketMessage.Write(ticket.Id, userId, byAdministrator, input?.Message, now);
            if (!write.IsSuccess)
            {
                return Result.Failure<TicketDetails>(write.Errors);
            }

            written = write.Value;
        }

        var changed = change(ticket, now);
        if (!changed.IsSuccess)
        {
            return Result.Failure<TicketDetails>(changed.Errors);
        }

        IReadOnlyList<long> fileIds = [];
        if (written is not null)
        {
            var attached = await AddMessageAsync(written, input?.FileIds, token);
            if (!attached.IsSuccess)
            {
                return Result.Failure<TicketDetails>(attached.Errors);
            }

            fileIds = attached.Value;
        }

        ticket.MarkRead(byAdministrator);
        audit.Record(action, nameof(Ticket), ticket.Id, new { State = ticket.State.ToString(), FileIds = fileIds });
        await NotifyAsync(ticket, byAdministrator, notice, token);
        await db.SaveAsync(token);
        return await DetailsAsync(ticket, byAdministrator, token);
    }

    /// <summary>Adds a message with the author's uploads as its attachments (R-0024 FR-1), in the ticket's building and
    /// the caller's transaction, and returns the files' ids.</summary>
    private async Task<Result<IReadOnlyList<long>>> AddMessageAsync(TicketMessage message, IReadOnlyList<long>? fileIds, CancellationToken token)
    {
        var linked = await files.LinkAsync(fileIds, "fileIds", TicketAttachment.MaxPerMessage, imagesOnly: false, token);
        if (!linked.IsSuccess)
        {
            return Result.Failure<IReadOnlyList<long>>(linked.Errors);
        }

        db.TicketMessages.Add(message);
        if (linked.Value.Count > 0)
        {
            await db.SaveAsync(token);
            db.TicketAttachments.AddRange(linked.Value.Select(f => TicketAttachment.Of(message.Id, f.Id)));
        }

        return Result.Success<IReadOnlyList<long>>([.. linked.Value.Select(f => f.Id)]);
    }

    /// <summary>Tells the other side: the building's managers for the administrator's steps, the administrators for the
    /// manager's.</summary>
    private async Task NotifyAsync(Ticket ticket, bool byAdministrator, string notice, CancellationToken token)
    {
        var recipients = byAdministrator
            ? await notices.ManagersAsync(ticket.TenantId, null, token)
            : await notices.AdministratorsAsync(null, token);
        await notices.NotifyAsync(recipients, "TicketSubject", [ticket.Id], notice, [ticket.Id, ticket.Category], token);
    }

    /// <summary>Email goes out only once the change is committed.</summary>
    private async Task<Result<TicketDetails>> AfterAsync(Result<TicketDetails> result, CancellationToken cancellationToken)
    {
        if (result.IsSuccess)
        {
            await notices.SendEmailsAsync(cancellationToken);
        }
        else
        {
            notices.Reset();
        }

        return result;
    }

    private async Task<TicketDetails> DetailsAsync(Ticket ticket, bool administrator, CancellationToken token)
    {
        var messages = await db.TicketMessages.IgnoreQueryFilters().AsNoTracking()
            .Where(m => m.TenantId == ticket.TenantId && m.TicketId == ticket.Id)
            .OrderBy(m => m.SentAt).ThenBy(m => m.Id)
            .ToListAsync(token);
        var messageIds = messages.Select(m => m.Id).ToList();
        var attachments = await db.TicketAttachments.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.TenantId == ticket.TenantId && messageIds.Contains(a.TicketMessageId))
            .OrderBy(a => a.FileId)
            .Select(a => new { a.TicketMessageId, a.FileId })
            .ToListAsync(token);
        var attached = await files.ItemsAsync(attachments.Select(a => (long?)a.FileId), token);
        var filesOf = attachments.ToLookup(a => a.TicketMessageId, a => attached[a.FileId]);
        var authors = await users.FindManyAsync([.. messages.Select(m => m.AuthorUserId).Append(ticket.OpenedByUserId).Distinct()], token);
        string Name(long userId) => authors.TryGetValue(userId, out var account) ? account.DisplayName : "";
        var buildings = await BuildingsAsync([ticket.TenantId], token);
        var now = clock.GetUtcNow();

        RouteChangeData? routeChange = null;
        if (ticket.Category == Category.RouteChange && ticket.RequestedRoute is not null)
        {
            var current = buildings.TryGetValue(ticket.TenantId, out var b) ? b.Route : null;
            var check = ticket.IsActive ? await BuildingRoutes.CheckChangeAsync(db, ticket.TenantId, current, ticket.RequestedRoute, token) : null;
            routeChange = new RouteChangeData(current, ticket.RequestedRoute, check?.IsSuccess == true, check is { IsSuccess: false } ? check.Errors[0].Code : null);
        }

        ManualVerificationData? manual = null;
        if (ticket.Category == Category.ManualVerification && ticket.PartyId is { } partyId && ticket.Mobile is { } mobile)
        {
            var party = await db.Parties.IgnoreQueryFilters().AsNoTracking()
                .Where(p => p.TenantId == ticket.TenantId && p.Id == partyId)
                .Select(p => new { p.DisplayName, p.PersonId })
                .SingleOrDefaultAsync(token);
            var personId = await db.VerifiedPersons.AsNoTracking().Where(p => p.Mobile == mobile).Select(p => (long?)p.Id).FirstOrDefaultAsync(token);
            manual = new ManualVerificationData(partyId, party?.DisplayName ?? "", mobile, party?.PersonId is not null, personId);
        }

        // A subscription claim's ticket carries the claim, which the administrator decides on the billing desk (R-0026 FR-4).
        Contracts.Billing.SubscriptionClaimItem? claimItem = null;
        if (ticket.Category == Category.Subscription)
        {
            var claim = await db.SubscriptionClaims.IgnoreQueryFilters().AsNoTracking()
                .SingleOrDefaultAsync(c => c.TenantId == ticket.TenantId && c.TicketId == ticket.Id, token);
            if (claim is not null)
            {
                var periodId = await db.SubscriptionPeriods.IgnoreQueryFilters().AsNoTracking()
                    .Where(p => p.TenantId == ticket.TenantId && p.ClaimId == claim.Id).Select(p => (long?)p.Id).SingleOrDefaultAsync(token);
                var (claimRoute, claimName) = buildings.TryGetValue(ticket.TenantId, out var named) ? named : (null, "");
                var receipts = await files.ItemsAsync([claim.ReceiptFileId], token);
                claimItem = Billing.Subscriptions.Item(claim, claimRoute, claimName, periodId, receipts);
            }
        }

        return new TicketDetails(
            Summary(ticket, buildings, administrator),
            Name(ticket.OpenedByUserId),
            ticket.EndedAt,
            !ticket.IsActive && ticket.EndedAt is { } ended && now - ended <= Ticket.ReopenPeriod,
            ticket.Decision is { } d ? (Contracts.Support.TicketDecision)(int)d : null,
            ticket.DecidedAt,
            routeChange,
            manual,
            [.. messages.Select(m => new TicketMessageItem(m.Id, m.ByAdministrator, Name(m.AuthorUserId), m.Body, m.SentAt, [.. filesOf[m.Id]]))],
            claimItem,
            await files.MaxSizeAsync(ticket.TenantId, token));
    }

    private static TicketSummary Summary(Ticket ticket, IReadOnlyDictionary<long, (string? Route, string Name)> buildings, bool administrator)
    {
        var (route, name) = buildings.TryGetValue(ticket.TenantId, out var building) ? building : (null, "");
        return new TicketSummary(
            ticket.Id,
            ticket.TenantId,
            route,
            name,
            (Contracts.Support.TicketCategory)(int)ticket.Category,
            ticket.Subject,
            (Contracts.Support.TicketState)(int)ticket.State,
            ticket.OpenedAt,
            ticket.LastActivityAt,
            ticket.WaitingSince,
            administrator ? ticket.UnreadByAdministrator : ticket.UnreadByManager);
    }

    /// <summary>The route and name of each building.</summary>
    private async Task<IReadOnlyDictionary<long, (string? Route, string Name)>> BuildingsAsync(IReadOnlyCollection<long> tenantIds, CancellationToken token)
    {
        var ids = tenantIds.Distinct().ToList();
        var found = await (from t in db.Tenants.AsNoTracking()
                           join b in db.Buildings.IgnoreQueryFilters().AsNoTracking() on t.Id equals b.TenantId into named
                           from b in named.DefaultIfEmpty()
                           where ids.Contains(t.Id)
                           select new { t.Id, t.Route, Name = b == null ? "" : b.Name }).ToListAsync(token);
        return found.ToDictionary(t => t.Id, t => ((string?)t.Route, t.Name));
    }

    private static IQueryable<Ticket> Filter(IQueryable<Ticket> tickets, IReadOnlyList<State>? states) =>
        states is null ? tickets : tickets.Where(t => states.Contains(t.State));

    /// <summary>A state name, <see cref="Unanswered"/> or <see cref="Active"/>; null for every state.</summary>
    private static Result<IReadOnlyList<State>?> ParseStates(string? state)
    {
        if (state is null)
        {
            return Result.Success<IReadOnlyList<State>?>(null);
        }

        if (string.Equals(state, Unanswered, StringComparison.OrdinalIgnoreCase))
        {
            return Result.Success<IReadOnlyList<State>?>([State.Open, State.WaitingForAdministrator]);
        }

        if (string.Equals(state, Active, StringComparison.OrdinalIgnoreCase))
        {
            return Result.Success<IReadOnlyList<State>?>([State.Open, State.WaitingForAdministrator, State.WaitingForManager]);
        }

        return state.Length > 0 && !char.IsAsciiDigit(state[0]) && Enum.TryParse<State>(state, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed)
            ? Result.Success<IReadOnlyList<State>?>([parsed])
            : Result.Failure<IReadOnlyList<State>?>([new DomainError(TextRules.InvalidFormat, "state")]);
    }
}
