using System.Globalization;
using System.Security.Cryptography;
using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Application.Messaging;
using BuildingHub.Application.Tenancy;
using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Errors;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.Buildings;
using BuildingHub.Domain.Calendar;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Messaging;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Application.Access;

/// <summary>How the bot reacts to an answer to an approval request.</summary>
public enum ApprovalAnswer
{
    Approved,
    Rejected,
    WrongNumber,

    /// <summary>Unknown, not sent to this chat, answered already, replaced or too old: nothing happened.</summary>
    Closed,
}

/// <summary>
/// Approval in the bot instead of a TOTP code (R-0003 FR-11, R-0021 FR-16). The site asks for one; the request goes to the
/// user's linked chat at once, never through the outbox, so an old one cannot arrive late; the person answers there; the page
/// waits for the answer and continues. The approval counts once, for the sign-in or action of the browser session that asked
/// (<see cref="ApprovalBinding"/>). A rejection or a wrong number counts as a failed sign-in. Every request, answer and use is
/// audited, in the chain of the action's building or, for a sign-in, of the platform.
/// </summary>
public sealed class Approvals(
    IAppDb db,
    IUserAccounts users,
    MessengerChannels channels,
    TenantScope tenant,
    IRequestContext request,
    AuditLog audit,
    TimeProvider clock)
{
    public const string OpenIndex = "IX_ApprovalRequest_Open";

    /// <summary>The start of the callback data of the buttons: this, the answer and the request's id.</summary>
    public const string CallbackPrefix = "p:";

    private const string Yes = "y";
    private const string No = "n";

    /// <summary>Whether the user has a chat to approve in, and a second factor it can stand for (R-0021 AC-12).</summary>
    public async Task<bool> IsAvailableAsync(long userId, CancellationToken cancellationToken) =>
        await FindChatAsync(userId, cancellationToken) is not null
        && await users.FindAsync(userId, cancellationToken) is { TotpEnabled: true, MergedIntoId: null };

    /// <summary>Asks the user to approve the sign-in <paramref name="signInId"/>, which waits for its second step. The answer
    /// has the number to show on the page. <paramref name="userAgent"/> only names the kind of device in the chat.</summary>
    public Task<Result<ApprovalResponse>> RequestSignInAsync(long userId, Guid signInId, string? userAgent, CancellationToken cancellationToken)
    {
        // Three different numbers of two digits; the page shows one of them, in no particular place of the row.
        var numbers = new HashSet<int>();
        while (numbers.Count < 3)
        {
            numbers.Add(RandomNumberGenerator.GetInt32(10, 100));
        }

        int[] shown = [.. numbers];
        var number = shown[RandomNumberGenerator.GetInt32(shown.Length)];
        return RequestAsync(
            new ApprovalBinding(userId, signInId, ApprovalPurpose.SignIn),
            number,
            (text, id) => new OutgoingMessage(
                0,
                text.Format("ApproveSignIn", text["Device." + DeviceOf(userAgent)], Moment(Building.DefaultTimeZone)),
                new ChoiceKeyboard(
                [
                    [.. shown.Select(n => new Choice(Invariant(n), Data(Invariant(n), id)))],
                    [new Choice(text["Reject"], Data(No, id))],
                ])),
            cancellationToken);
    }

    /// <summary>Asks the signed-in user to approve an action in the building the request works in.</summary>
    public async Task<Result<ApprovalResponse>> RequestActionAsync(RequestApprovalRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (!Enum.IsDefined(input.Action))
        {
            return new DomainError(ErrorCodes.InvalidRequest, "action");
        }

        if (request.SessionId is not { } session)
        {
            return new DomainError(AccessErrors.ApprovalUnavailable);
        }

        var purpose = Enum.Parse<ApprovalPurpose>(input.Action.ToString());
        var building = await db.Buildings.AsNoTracking().SingleAsync(cancellationToken);
        string? year = null;
        if (purpose is ApprovalPurpose.CloseFiscalYear or ApprovalPurpose.ReopenFiscalYear)
        {
            year = await db.FiscalYears.AsNoTracking().Where(y => y.Id == input.TargetId).Select(y => y.Label).SingleOrDefaultAsync(cancellationToken);
            if (year is null)
            {
                return new DomainError(ErrorCodes.NotFound);
            }
        }

        return await RequestAsync(
            new ApprovalBinding(request.UserId!.Value, session, purpose, tenant.TenantId, input.TargetId),
            null,
            (text, id) => new OutgoingMessage(
                0,
                text.Format("ApproveAction", text.Format("Action." + purpose, year ?? ""), building.Name, Moment(building.TimeZone)),
                new ChoiceKeyboard([[new Choice(text["Approve"], Data(Yes, id)), new Choice(text["Reject"], Data(No, id))]])),
            cancellationToken);
    }

    /// <summary>The state of a request, for the page that made it; not found for any other session.</summary>
    public async Task<Result<ApprovalResponse>> GetAsync(long id, long userId, Guid? sessionId, CancellationToken cancellationToken)
    {
        var approval = await db.ApprovalRequests.AsNoTracking()
            .SingleOrDefaultAsync(r => r.Id == id && r.UserId == userId && r.SessionId == sessionId, cancellationToken);
        return approval is null ? new DomainError(ErrorCodes.NotFound) : Describe(approval);
    }

    /// <summary>True when the person rejected the sign-in, or picked a wrong number for it: it is over, for the code too.</summary>
    public Task<bool> IsRejectedAsync(long userId, Guid signInId, CancellationToken cancellationToken) =>
        db.ApprovalRequests.AnyAsync(r => r.UserId == userId && r.SessionId == signInId && r.Status == ApprovalStatus.Rejected, cancellationToken);

    /// <summary>Uses the approval up for <paramref name="binding"/>: null when it was one for exactly that (R-0021 AC-11).
    /// After an error the caller saves nothing more.</summary>
    public async Task<DomainError?> UseAsync(long id, ApprovalBinding binding, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(binding);
        var account = await users.FindAsync(binding.UserId, cancellationToken);
        if (account is null or { IsLockedOut: true })
        {
            return new DomainError(ErrorCodes.LockedOut);
        }

        var approval = await db.ApprovalRequests.SingleOrDefaultAsync(r => r.Id == id && r.UserId == binding.UserId, cancellationToken);
        if (approval is null || !account.TotpEnabled || !approval.CanBeUsedFor(binding, clock.GetUtcNow())
            || !await db.MessengerAccounts.AnyAsync(a => a.Id == approval.MessengerAccountId && a.EndedAt == null, cancellationToken))
        {
            audit.Record("access.approval_refused", nameof(ApprovalRequest), approval?.Id, new { Purpose = binding.Purpose.ToString() }, binding.UserId);
            await db.SaveAsync(cancellationToken);
            return new DomainError(AccessErrors.ApprovalInvalid);
        }

        approval.Use(clock.GetUtcNow());
        audit.Record("access.approval_used", nameof(ApprovalRequest), approval.Id, new { Purpose = binding.Purpose.ToString() }, binding.UserId);
        try
        {
            await db.SaveAsync(cancellationToken);
            return null;
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another request used it, or replaced it, at the same moment.
            return new DomainError(AccessErrors.ApprovalInvalid);
        }
    }

    /// <summary>An answer from the chat of <paramref name="link"/>, whose person has the account
    /// <paramref name="userId"/>.</summary>
    public async Task<ApprovalAnswer> AnswerAsync(string data, MessengerAccount link, long userId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(link);
        var parts = data.Split(':');
        if (parts.Length != 3 || !long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var id))
        {
            return ApprovalAnswer.Closed;
        }

        var building = await db.ApprovalRequests.AsNoTracking().Where(r => r.Id == id).Select(r => r.TenantId).SingleOrDefaultAsync(cancellationToken);
        using var visit = building is { } visited ? tenant.Visit(visited) : null;
        try
        {
            var answered = await db.InTransactionAsync<ApprovalAnswer>(token => AnswerAsync(id, parts[1], link.Id, userId, token), cancellationToken);
            return answered.Value;
        }
        catch (DbUpdateConcurrencyException)
        {
            // A second answer, or a newer request, came first.
            return ApprovalAnswer.Closed;
        }
    }

    private async Task<Result<ApprovalAnswer>> AnswerAsync(long id, string answer, long linkId, long userId, CancellationToken token)
    {
        var now = clock.GetUtcNow();
        var approval = await db.ApprovalRequests.SingleOrDefaultAsync(r => r.Id == id && r.UserId == userId && r.MessengerAccountId == linkId, token);
        if (approval is null || !approval.CanBeAnswered(now))
        {
            return ApprovalAnswer.Closed;
        }

        var outcome = answer == No ? ApprovalAnswer.Rejected
            : (approval.Number is null) != (answer == Yes) ? ApprovalAnswer.Closed
            : approval.Number is not { } number ? ApprovalAnswer.Approved
            : answer == Invariant(number) ? ApprovalAnswer.Approved
            : ApprovalAnswer.WrongNumber;
        if (outcome == ApprovalAnswer.Closed)
        {
            return outcome;
        }

        approval.Answer(outcome == ApprovalAnswer.Approved, now);
        audit.Record(
            outcome switch
            {
                ApprovalAnswer.Approved => "access.approval_approved",
                ApprovalAnswer.Rejected => "access.approval_rejected",
                _ => "access.approval_wrong_number",
            },
            nameof(ApprovalRequest),
            approval.Id,
            new { Purpose = approval.Purpose.ToString() },
            userId);
        await db.SaveAsync(token);
        if (outcome != ApprovalAnswer.Approved && await users.CountFailureAsync(userId, token))
        {
            audit.Record("access.locked_out", "UserAccount", userId, new { Method = "approval" }, userId);
            await db.SaveAsync(token);
        }

        return outcome;
    }

    /// <summary>Records the request in place of the user's open one, then sends it. One that cannot be sent is taken
    /// back.</summary>
    private async Task<Result<ApprovalResponse>> RequestAsync(
        ApprovalBinding binding,
        int? number,
        Func<BotText, long, OutgoingMessage> message,
        CancellationToken cancellationToken)
    {
        var account = await users.FindAsync(binding.UserId, cancellationToken);
        if (account is { IsLockedOut: true })
        {
            return new DomainError(ErrorCodes.LockedOut);
        }

        var chat = await FindChatAsync(binding.UserId, cancellationToken);
        if (chat is null || account is not { TotpEnabled: true, MergedIntoId: null } || channels.For(chat.Messenger) is not { } channel)
        {
            return new DomainError(AccessErrors.ApprovalUnavailable);
        }

        Result<long> created;
        try
        {
            created = await db.InTransactionAsync(token => CreateAsync(binding, chat.Id, number, token), cancellationToken);
        }
        catch (Exception e) when (e is DbUpdateConcurrencyException || (e is DbUpdateException update && db.IsUniqueViolation(update, OpenIndex)))
        {
            // Two requests at the same moment, or an answer to the one being replaced.
            return new DomainError(ErrorCodes.Conflict);
        }

        if (!created.IsSuccess)
        {
            return Result.Failure<ApprovalResponse>(created.Errors);
        }

        // Like the bot's other notices, in Persian: the messenger tells no language outside an update.
        var sent = await channel.SendAsync(message(BotText.For(null), created.Value) with { ChatId = chat.ChatId }, cancellationToken);
        var approval = await db.ApprovalRequests.SingleAsync(r => r.Id == created.Value, cancellationToken);
        if (sent.Ok)
        {
            return Describe(approval);
        }

        approval.Revoke();
        audit.Record("access.approval_not_sent", nameof(ApprovalRequest), approval.Id, new { sent.Error }, binding.UserId);
        try
        {
            await db.SaveAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // A newer request replaced it already.
        }

        return new DomainError(AccessErrors.ApprovalNotSent);
    }

    private async Task<Result<long>> CreateAsync(ApprovalBinding binding, long messengerAccountId, int? number, CancellationToken token)
    {
        var now = clock.GetUtcNow();
        var since = now - ApprovalRequest.LimitWindow;
        if (await db.ApprovalRequests.CountAsync(r => r.UserId == binding.UserId && r.CreatedAt > since, token) >= ApprovalRequest.Limit)
        {
            return new DomainError(AccessErrors.ApprovalLimit);
        }

        foreach (var open in await db.ApprovalRequests
            .Where(r => r.UserId == binding.UserId && (r.Status == ApprovalStatus.Pending || r.Status == ApprovalStatus.Approved))
            .ToListAsync(token))
        {
            open.Revoke();
        }

        await db.SaveAsync(token);
        var approval = ApprovalRequest.Create(binding, messengerAccountId, number, now);
        db.ApprovalRequests.Add(approval);
        await db.SaveAsync(token);
        audit.Record("access.approval_requested", nameof(ApprovalRequest), approval.Id, new { Purpose = binding.Purpose.ToString(), binding.TargetId }, binding.UserId);
        await db.SaveAsync(token);
        return approval.Id;
    }

    /// <summary>The user's open link to the platform bot, on the messenger the bot runs on now.</summary>
    private async Task<MessengerAccount?> FindChatAsync(long userId, CancellationToken cancellationToken)
    {
        var settings = await db.PlatformSettings.AsNoTracking().SingleAsync(cancellationToken);
        return settings.BotConfigured
            ? await db.MessengerAccounts.AsNoTracking()
                .Where(a => a.Messenger == settings.BotMessenger && a.EndedAt == null
                    && db.VerifiedPersons.Any(p => p.Id == a.PersonId && p.UserAccountId == userId))
                .SingleOrDefaultAsync(cancellationToken)
            : null;
    }

    private ApprovalResponse Describe(ApprovalRequest approval)
    {
        var now = clock.GetUtcNow();
        var state = approval.CanBeAnswered(now) ? ApprovalState.Waiting
            : approval.IsApproved(now) ? ApprovalState.Approved
            : approval.Status == ApprovalStatus.Rejected ? ApprovalState.Rejected
            : ApprovalState.Expired;
        return new ApprovalResponse(approval.Id, state, approval.ExpiresAt, approval.Number);
    }

    /// <summary>Now, as a Solar Hijri date and the time in <paramref name="timeZone"/>.</summary>
    private string Moment(string timeZone)
    {
        var local = TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById(timeZone));
        return $"{SolarHijriCalendar.FromGregorian(DateOnly.FromDateTime(local.DateTime))} {local.ToString("HH:mm", CultureInfo.InvariantCulture)}";
    }

    /// <summary>The kind of device a browser says it runs on: a hint for the person, never proof of anything.</summary>
    public static string DeviceOf(string? userAgent)
    {
        var agent = userAgent ?? "";
        return Has("Android") ? "Android"
            : Has("iPhone") || Has("iPad") ? "Apple"
            : Has("Windows") ? "Windows"
            : Has("Macintosh") ? "Mac"
            : Has("Linux") || Has("X11") ? "Linux"
            : "Other";

        bool Has(string name) => agent.Contains(name, StringComparison.OrdinalIgnoreCase);
    }

    private static string Data(string answer, long id) => $"{CallbackPrefix}{answer}:{Invariant(id)}";

    private static string Invariant(long number) => number.ToString(CultureInfo.InvariantCulture);
}
