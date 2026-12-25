using System.Globalization;
using BuildingHub.Application.Access;
using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Application.Tenancy;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Identity;
using BuildingHub.Domain.Messaging;
using BuildingHub.Domain.People;
using BuildingHub.Domain.Platform;
using Microsoft.EntityFrameworkCore;
using AcceptOutcome = BuildingHub.Contracts.Tenancy.AcceptOutcome;
using InvitationState = BuildingHub.Contracts.Tenancy.InvitationState;

namespace BuildingHub.Application.Messaging;

/// <summary>
/// The verification part of the platform bot (R-0021 FR-15; ADR 0021 point 2; step T.3b). For every update: answered
/// once (de-duplicated by update ID), only in private chats (R-0021 NFR-2), acting as the verified person behind the
/// sender's messenger user ID, never a handle (ADR 0018). It verifies a mobile from the sender's own shared contact
/// (refusing anyone else's, R-0021 AC-2), moves a verified number that another messenger account shares (R-0023 FR-12,
/// AC-11), lists invitations to accept or decline through the same use cases as the site, and sends one-time sign-in
/// and password reset links. Bot actions are audited with the messenger as their channel (R-0021 NFR-1). Step T.3c adds
/// a TOTP code before an account with TOTP is linked (R-0021 FR-5), the person's confirmation of a merge of two verified
/// persons (ADR 0021 point 9), and a link to the site's page for creating a building (R-0023 FR-2). Step 3.5b takes the
/// answers to approval requests from the site (R-0021 FR-16).
/// </summary>
public sealed class PlatformBot(
    IAppDb db,
    IUserAccounts users,
    Invitations invitations,
    OneTimeLinks links,
    PersonMerges merges,
    Approvals approvals,
    UserRoles roles,
    TenantScope tenant,
    AuditLog audit,
    BotActor actor,
    MessengerChannels channels,
    ISiteLinks site,
    TimeProvider clock)
{
    public const string ReceivedUpdateKey = "PK_ReceivedUpdate";

    /// <summary>The start parameter of a connect link from the site: <c>c_</c> and the link's token.</summary>
    public const string ConnectPrefix = "c_";

    /// <summary>The start parameter of a merge link from the site: <c>g_</c> and the link's token.</summary>
    public const string MergePrefix = "g_";

    /// <summary>The client page for creating a building.</summary>
    public const string NewBuildingPath = "account/buildings/new";

    private const string MergeYesData = "g:y";
    private const string MergeNoData = "g:n";

    private const string MenuData = "m";
    private const string InvitationsData = "i";
    private const string SignInData = "s";
    private const string ResetData = "r";
    private const string AcceptPrefix = "a:";
    private const string DeclinePrefix = "d:";

    public async Task HandleAsync(Messenger messenger, IncomingUpdate update, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(update);
        var channel = channels.For(messenger) ?? throw new InvalidOperationException($"No adapter for {messenger}.");
        if (!await FirstTimeAsync(messenger, update.UpdateId, cancellationToken))
        {
            return;
        }

        if (update.CallbackId is not null)
        {
            await channel.AnswerCallbackAsync(update.CallbackId, cancellationToken);
        }

        // Groups and channels are ignored (R-0021 NFR-2); the alerts channel comes with M4B.
        if (!update.PrivateChat)
        {
            return;
        }

        var chat = new Chat(channel, messenger, update, BotText.For(update.LanguageCode));
        var link = await OpenLinkAsync(messenger, update.SenderId, cancellationToken);
        var person = link is null ? null : await db.VerifiedPersons.AsNoTracking().SingleAsync(p => p.Id == link.PersonId, cancellationToken);
        actor.Act(messenger, person?.UserAccountId);
        var conversation = await ConversationAsync(messenger, update, cancellationToken);

        if (update.Contact is not null)
        {
            await OnContactAsync(chat, update.Contact, cancellationToken);
            return;
        }

        // An answer to an approval request counts whatever the chat was doing; the site waits for it.
        if (update.CallbackData?.StartsWith(Approvals.CallbackPrefix, StringComparison.Ordinal) == true)
        {
            var answer = link is not null && person?.UserAccountId is { } approver
                ? await approvals.AnswerAsync(update.CallbackData, link, approver, cancellationToken)
                : ApprovalAnswer.Closed;
            await chat.SendAsync(chat.Text["Approval." + answer], null, cancellationToken);
            return;
        }

        var text = update.Text?.Trim() ?? "";
        if (text.StartsWith("/start", StringComparison.Ordinal))
        {
            await OnStartAsync(chat, conversation, person, text.Length > 6 ? text[6..].Trim() : "", cancellationToken);
            return;
        }

        if (conversation.Step == ConversationStep.AwaitingTotp && update.CallbackData is null && !text.StartsWith('/'))
        {
            await OnTotpAsync(chat, conversation, text, cancellationToken);
            return;
        }

        if (conversation.Step == ConversationStep.AwaitingMergeConfirmation && update.CallbackData is MergeYesData or MergeNoData)
        {
            await OnMergeAnswerAsync(chat, conversation, person, update.CallbackData == MergeYesData, cancellationToken);
            return;
        }

        if (person is null && conversation.Step is ConversationStep.AwaitingFirstName or ConversationStep.AwaitingLastName && update.CallbackData is null)
        {
            await OnNameAsync(chat, conversation, text, cancellationToken);
            return;
        }

        if (person is null || person.UserAccountId is not { } userId)
        {
            await chat.AskContactAsync(chat.Text["Welcome"], cancellationToken);
            return;
        }

        var choice = update.CallbackData ?? text switch
        {
            "/invitations" => InvitationsData,
            "/signin" => SignInData,
            "/reset" => ResetData,
            _ => MenuData,
        };
        await OnChoiceAsync(chat, userId, choice, cancellationToken);
    }

    private async Task<bool> FirstTimeAsync(Messenger messenger, long updateId, CancellationToken cancellationToken)
    {
        if (await db.ReceivedUpdates.AnyAsync(u => u.Messenger == messenger && u.UpdateId == updateId, cancellationToken))
        {
            return false;
        }

        // Two deliveries of one update at the same moment: the key lets one of them through.
        var received = new ReceivedUpdate(messenger, updateId, clock.GetUtcNow());
        db.ReceivedUpdates.Add(received);
        try
        {
            await db.SaveAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException e) when (db.IsUniqueViolation(e, ReceivedUpdateKey))
        {
            db.Detach(received);
            return false;
        }
    }

    private Task<MessengerAccount?> OpenLinkAsync(Messenger messenger, long senderId, CancellationToken cancellationToken) =>
        db.MessengerAccounts.SingleOrDefaultAsync(a => a.Messenger == messenger && a.ProviderUserId == senderId && a.EndedAt == null, cancellationToken);

    private async Task<Conversation> ConversationAsync(Messenger messenger, IncomingUpdate update, CancellationToken cancellationToken)
    {
        var conversation = await db.Conversations.SingleOrDefaultAsync(c => c.Messenger == messenger && c.ChatId == update.ChatId, cancellationToken);
        var now = clock.GetUtcNow();
        if (conversation is not null && conversation.ProviderUserId != update.SenderId)
        {
            db.Conversations.Remove(conversation);
            await db.SaveAsync(cancellationToken);
            conversation = null;
        }

        if (conversation is null)
        {
            conversation = new Conversation(messenger, update.ChatId, update.SenderId);
            conversation.Reset(now);
            db.Conversations.Add(conversation);
            await db.SaveAsync(cancellationToken);
        }
        else if (conversation.Step != ConversationStep.Idle && conversation.IsStale(now))
        {
            conversation.Reset(now);
            await db.SaveAsync(cancellationToken);
        }

        return conversation;
    }

    private async Task OnStartAsync(Chat chat, Conversation conversation, VerifiedPerson? person, string parameter, CancellationToken cancellationToken)
    {
        // The parameter is untrusted text (the spike found it URL-decoded and of any length). Only a connect token from
        // the site is read; a building route from a manager's link is a greeting hint and authorizes nothing.
        if (parameter.StartsWith(MergePrefix, StringComparison.Ordinal))
        {
            await OnMergeLinkAsync(chat, conversation, person, parameter[MergePrefix.Length..], cancellationToken);
            return;
        }

        if (parameter.StartsWith(ConnectPrefix, StringComparison.Ordinal))
        {
            var used = await links.UseAsync(parameter[ConnectPrefix.Length..], OneTimeLinkPurpose.Connect, cancellationToken);
            if (!used.IsSuccess)
            {
                await db.SaveAsync(cancellationToken);
                await chat.SendAsync(chat.Text["ConnectInvalid"], null, cancellationToken);
                return;
            }

            conversation.Reset(clock.GetUtcNow());
            conversation.Connect(used.Value, clock.GetUtcNow());
            await db.SaveAsync(cancellationToken);
            var account = await users.FindAsync(used.Value, cancellationToken);
            await chat.AskContactAsync(chat.Text.Format("ConnectStarted", account?.DisplayName ?? ""), cancellationToken);
            return;
        }

        if (conversation.Step != ConversationStep.Idle)
        {
            conversation.Reset(clock.GetUtcNow());
            await db.SaveAsync(cancellationToken);
        }

        if (person?.UserAccountId is { } userId)
        {
            await OnChoiceAsync(chat, userId, MenuData, cancellationToken);
            return;
        }

        await chat.AskContactAsync(chat.Text["Welcome"], cancellationToken);
    }

    /// <summary>A shared contact: refused unless it is the sender's own and not forwarded (R-0021 AC-2, R-0023 AC-10).</summary>
    private async Task OnContactAsync(Chat chat, SharedContact contact, CancellationToken cancellationToken)
    {
        var update = chat.Update;
        if (update.Forwarded || contact.UserId is null || contact.UserId != update.SenderId)
        {
            audit.Record("messaging.contact_refused", nameof(MessengerAccount), null, new { Messenger = chat.Messenger.ToString(), Reason = "not_own" });
            await db.SaveAsync(cancellationToken);
            await chat.AskContactAsync(chat.Text["ContactNotOwn"], cancellationToken);
            return;
        }

        var mobile = NormalizeShared(contact.PhoneNumber);
        if (mobile is null)
        {
            await chat.AskContactAsync(chat.Text["ContactNotAccepted"], cancellationToken);
            return;
        }

        var outcome = await db.InTransactionAsync<VerifyOutcome>(token => VerifyAsync(chat, mobile, false, token), cancellationToken);
        await ReplyAsync(chat, outcome.IsSuccess ? outcome.Value : VerifyOutcome.Refused, mobile, cancellationToken);
    }

    private enum VerifyOutcome
    {
        AlreadyVerified,
        Linked,
        NumberChanged,
        AskNames,
        ConnectMismatch,
        Refused,
        AskTotp,
        EnrolTotpFirst,
    }

    /// <summary>What the contact share does. An account with TOTP is linked only after a current code
    /// (<paramref name="totpPassed"/>; R-0021 FR-5): the bot asks for it and runs this again once it is right.</summary>
    private async Task<Result<VerifyOutcome>> VerifyAsync(Chat chat, string mobile, bool totpPassed, CancellationToken token)
    {
        var now = clock.GetUtcNow();
        var update = chat.Update;
        var conversation = await db.Conversations.SingleAsync(c => c.Messenger == chat.Messenger && c.ChatId == update.ChatId, token);
        var senderLink = await OpenLinkAsync(chat.Messenger, update.SenderId, token);
        var senderPerson = senderLink is null ? null : await db.VerifiedPersons.SingleAsync(p => p.Id == senderLink.PersonId, token);
        var holder = await db.VerifiedPersons.SingleOrDefaultAsync(p => p.Mobile == mobile, token);
        if (holder is not null && holder.Id == senderPerson?.Id)
        {
            return VerifyOutcome.AlreadyVerified;
        }

        if (holder is not null)
        {
            var holderLinks = await db.MessengerAccounts.Where(a => a.PersonId == holder.Id && a.EndedAt == null).ToListAsync(token);
            if (holderLinks.Count == 0 && senderPerson is null && conversation.ConnectUserId is null)
            {
                // A person the administrator verified by hand uses the bot for the first time.
                if (await TotpGateAsync(conversation, holder.UserAccountId, mobile, totpPassed, token) is { } gate)
                {
                    return gate;
                }

                db.MessengerAccounts.Add(MessengerAccount.Link(chat.Messenger, update.SenderId, update.ChatId, holder.Id, mobile, now));
                audit.Record("messaging.linked", nameof(VerifiedPerson), holder.Id, new { Messenger = chat.Messenger.ToString(), Mobile = AccountRules.MaskPhone(mobile) }, holder.UserAccountId);
                conversation.Reset(now);
                await db.SaveAsync(token);
                actor.Act(chat.Messenger, holder.UserAccountId);
                return VerifyOutcome.Linked;
            }

            await MoveNumberAsync(chat, holder, holderLinks, now, token);
        }

        if (senderPerson is not null && senderLink is not null)
        {
            // The messenger's own change of number on the same messenger account (ADR 0021 point 7).
            senderPerson.VerifyMobile(mobile, now, VerificationMethod.Messenger);
            senderLink.End(now);
            await db.SaveAsync(token);
            db.MessengerAccounts.Add(MessengerAccount.Link(chat.Messenger, update.SenderId, update.ChatId, senderPerson.Id, mobile, now));
            if (senderPerson.UserAccountId is { } userId)
            {
                var marked = await users.MarkVerifiedAsync(userId, mobile, senderPerson.DisplayName, token);
                if (!marked.IsSuccess)
                {
                    return Result.Failure<VerifyOutcome>(marked.Errors);
                }
            }

            audit.Record("identity.mobile_changed", nameof(VerifiedPerson), senderPerson.Id, new { Mobile = AccountRules.MaskPhone(mobile) }, senderPerson.UserAccountId);
            conversation.Reset(now);
            await db.SaveAsync(token);
            return VerifyOutcome.NumberChanged;
        }

        if (conversation.ConnectUserId is { } target)
        {
            var account = await users.FindAsync(target, token);
            var targetPerson = await db.VerifiedPersons.SingleOrDefaultAsync(p => p.UserAccountId == target, token);
            // An account that never verified (the first administrator, accounts from M1) verifies its own number only.
            if (account is null || targetPerson?.Mobile is not null || (targetPerson is null && account.Phone != mobile))
            {
                return VerifyOutcome.ConnectMismatch;
            }

            if (await TotpGateAsync(conversation, target, mobile, totpPassed, token) is { } gate)
            {
                return gate;
            }

            if (targetPerson is not null)
            {
                // The person whose number moved verifies their new one (ADR 0021 point 7).
                targetPerson.VerifyMobile(mobile, now, VerificationMethod.Messenger);
                await db.SaveAsync(token);
                db.MessengerAccounts.Add(MessengerAccount.Link(chat.Messenger, update.SenderId, update.ChatId, targetPerson.Id, mobile, now));
                var marked = await users.MarkVerifiedAsync(target, mobile, targetPerson.DisplayName, token);
                if (!marked.IsSuccess)
                {
                    return Result.Failure<VerifyOutcome>(marked.Errors);
                }

                audit.Record("identity.verified", nameof(VerifiedPerson), targetPerson.Id, new { UserId = target, Mobile = AccountRules.MaskPhone(mobile), Method = "Messenger" }, target);
                conversation.Reset(now);
                await db.SaveAsync(token);
                actor.Act(chat.Messenger, target);
                return VerifyOutcome.Linked;
            }
        }
        else if (await UnverifiedHolderAsync(mobile, token) is { } unverified
            && await TotpGateAsync(conversation, unverified, mobile, totpPassed, token) is { } gate)
        {
            return gate;
        }

        conversation.AskFirstName(mobile, now);
        await db.SaveAsync(token);
        return VerifyOutcome.AskNames;
    }

    /// <summary>An account that has <paramref name="mobile"/> but never verified it (the first administrator, accounts
    /// from M1); not one whose verified person lost the number in a move, which keeps its account apart.</summary>
    private async Task<long?> UnverifiedHolderAsync(string mobile, CancellationToken token) =>
        await users.FindByLoginAsync(mobile, token) is { PhoneVerified: false } holder && holder.Phone == mobile
            && !await db.VerifiedPersons.AnyAsync(p => p.UserAccountId == holder.Id, token)
            ? holder.Id
            : null;

    /// <summary>Null when <paramref name="userId"/> may be linked now. An account with TOTP waits for a code; one that
    /// must have TOTP and has not set it up is sent to the site first (ADR 0018).</summary>
    private async Task<VerifyOutcome?> TotpGateAsync(Conversation conversation, long? userId, string mobile, bool totpPassed, CancellationToken token)
    {
        if (totpPassed || userId is not { } id)
        {
            return null;
        }

        if ((await users.FindAsync(id, token))?.TotpEnabled == true)
        {
            conversation.AskTotp(mobile, clock.GetUtcNow());
            await db.SaveAsync(token);
            return VerifyOutcome.AskTotp;
        }

        if (await roles.RequiresTotpAsync(id, token))
        {
            conversation.Reset(clock.GetUtcNow());
            await db.SaveAsync(token);
            return VerifyOutcome.EnrolTotpFirst;
        }

        return null;
    }

    /// <summary>A code sent while the bot waits for TOTP. The message is deleted from the chat whatever it holds; a
    /// wrong code counts as a failed sign-in and is audited, so the account locks out as on the site.</summary>
    private async Task OnTotpAsync(Chat chat, Conversation conversation, string text, CancellationToken cancellationToken)
    {
        if (chat.Update.MessageId is { } messageId)
        {
            await chat.Channel.DeleteMessageAsync(chat.Update.ChatId, messageId, cancellationToken);
        }

        var mobile = conversation.ProvedMobile;
        var userId = mobile is null ? null
            : conversation.ConnectUserId
                ?? await db.VerifiedPersons.Where(p => p.Mobile == mobile).Select(p => p.UserAccountId).SingleOrDefaultAsync(cancellationToken)
                ?? await UnverifiedHolderAsync(mobile, cancellationToken);
        if (userId is not { } id)
        {
            conversation.Reset(clock.GetUtcNow());
            await db.SaveAsync(cancellationToken);
            await chat.AskContactAsync(chat.Text["Welcome"], cancellationToken);
            return;
        }

        var check = await users.CheckTotpAsync(id, text, cancellationToken);
        if (check is TotpCheck.Invalid or TotpCheck.LockedOut)
        {
            audit.Record("access.totp_failed", "UserAccount", id, new { Messenger = chat.Messenger.ToString(), LockedOut = check == TotpCheck.LockedOut }, id);
            if (check == TotpCheck.LockedOut)
            {
                conversation.Reset(clock.GetUtcNow());
            }

            await db.SaveAsync(cancellationToken);
            await chat.SendAsync(chat.Text[check == TotpCheck.LockedOut ? "TotpLockedOut" : "TotpWrong"], null, cancellationToken);
            return;
        }

        var outcome = await db.InTransactionAsync<VerifyOutcome>(token => VerifyAsync(chat, mobile!, check == TotpCheck.Valid, token), cancellationToken);
        await ReplyAsync(chat, outcome.IsSuccess ? outcome.Value : VerifyOutcome.Refused, mobile!, cancellationToken);
    }

    /// <summary>A merge link from the site, opened in a chat whose sender is verified as another person: the bot asks
    /// the person to confirm that both are them (ADR 0021 point 9). The link is used only when the chat can confirm.</summary>
    private async Task OnMergeLinkAsync(Chat chat, Conversation conversation, VerifiedPerson? person, string token, CancellationToken cancellationToken)
    {
        if (person?.UserAccountId is null)
        {
            await chat.AskContactAsync(chat.Text["MergeNeedsVerified"], cancellationToken);
            return;
        }

        var used = await links.UseAsync(token, OneTimeLinkPurpose.Merge, cancellationToken);
        var old = used.IsSuccess ? await users.FindAsync(used.Value, cancellationToken) : null;
        if (old is null || !await db.VerifiedPersons.AnyAsync(p => p.UserAccountId == old.Id && p.MergedIntoId == null, cancellationToken))
        {
            await db.SaveAsync(cancellationToken);
            await chat.SendAsync(chat.Text["MergeInvalid"], null, cancellationToken);
            return;
        }

        if (old.Id == person.UserAccountId)
        {
            await db.SaveAsync(cancellationToken);
            await chat.SendAsync(chat.Text["MergeSame"], null, cancellationToken);
            return;
        }

        conversation.AskMerge(old.Id, clock.GetUtcNow());
        await db.SaveAsync(cancellationToken);
        var oldName = old.UserName is null ? old.DisplayName : $"{old.DisplayName} ({old.UserName})";
        await chat.SendAsync(chat.Text.Format("MergeAsk", oldName, person.DisplayName), new ChoiceKeyboard(
        [
            [new Choice(chat.Text["MergeYes"], MergeYesData), new Choice(chat.Text["MergeNo"], MergeNoData)],
        ]), cancellationToken);
    }

    private async Task OnMergeAnswerAsync(Chat chat, Conversation conversation, VerifiedPerson? person, bool confirmed, CancellationToken cancellationToken)
    {
        var oldUserId = conversation.ConnectUserId;
        conversation.Reset(clock.GetUtcNow());
        await db.SaveAsync(cancellationToken);
        if (!confirmed || oldUserId is not { } old || person is null)
        {
            await chat.SendAsync(chat.Text["MergeCancelled"], null, cancellationToken);
            return;
        }

        var requested = await merges.RequestAsync(old, person.Id, cancellationToken);
        await chat.SendAsync(chat.Text[requested.IsSuccess ? "MergeRequested" : "MergeInvalid"], null, cancellationToken);
    }

    /// <summary>The verified <paramref name="holder"/>'s number was shared by another messenger account (ADR 0021
    /// point 7, faults 5 and 6): the holder keeps their account, links and memberships, but loses the verified mobile;
    /// their messenger links end, their sessions end and their open sign-in, reset and connect links are revoked, and
    /// they are told in their old chat.</summary>
    private async Task MoveNumberAsync(Chat chat, VerifiedPerson holder, List<MessengerAccount> holderLinks, DateTimeOffset now, CancellationToken token)
    {
        var mobile = holder.Mobile;
        foreach (var old in holderLinks)
        {
            old.End(now);
            db.OutboundMessages.Add(OutboundMessage.Queue(old.Messenger, old.ChatId, BotText.For(null)["NumberMoved"], now));
        }

        holder.ReleaseMobile(now);
        if (holder.UserAccountId is { } userId)
        {
            await users.ReleasePhoneAsync(userId, token);
            await links.RevokeAllAsync(userId, token);
        }

        var changes = new
        {
            Mobile = AccountRules.MaskPhone(mobile),
            ToMessenger = chat.Messenger.ToString(),
            EndedLinks = holderLinks.Count,
        };
        audit.Record("identity.number_moved", nameof(VerifiedPerson), holder.Id, changes, holder.UserAccountId);
        await db.SaveAsync(token);

        // Also in the chain of every building the person belongs to (ADR 0021 point 10).
        foreach (var building in await PersonBuildings.OfAsync(db, holder.Id, holder.UserAccountId, token))
        {
            using (tenant.Visit(building))
            {
                audit.Record("identity.number_moved", nameof(VerifiedPerson), holder.Id, changes, holder.UserAccountId);
                await db.SaveAsync(token);
            }
        }
    }

    private async Task OnNameAsync(Chat chat, Conversation conversation, string text, CancellationToken cancellationToken)
    {
        var errors = new List<DomainError>();
        var name = TextRules.RequiredText(text, BuildingParty.NameMaxLength, "name", errors);
        if (errors.Count > 0 || text.StartsWith('/'))
        {
            await chat.SendAsync(chat.Text.Format("NameInvalid", BuildingParty.NameMaxLength.ToString(CultureInfo.InvariantCulture)), null, cancellationToken);
            return;
        }

        if (conversation.Step == ConversationStep.AwaitingFirstName)
        {
            conversation.AskLastName(name, clock.GetUtcNow());
            await db.SaveAsync(cancellationToken);
            var suggestion = await SuggestedNameAsync(conversation.ProvedMobile!, cancellationToken);
            await chat.SendAsync(chat.Text["AskLastName"], suggestion is null ? new RemoveKeyboard() : new SuggestionKeyboard([suggestion.Value.Last]), cancellationToken);
            return;
        }

        var mobile = conversation.ProvedMobile!;
        var created = await db.InTransactionAsync<VerifiedPerson>(token => CreatePersonAsync(chat, mobile, name, token), cancellationToken);
        if (!created.IsSuccess)
        {
            // Someone verified the number meanwhile, or the account refused it: start over.
            conversation = await db.Conversations.SingleAsync(c => c.Messenger == chat.Messenger && c.ChatId == chat.Update.ChatId, cancellationToken);
            conversation.Reset(clock.GetUtcNow());
            await db.SaveAsync(cancellationToken);
            await chat.AskContactAsync(chat.Text["ContactNotAccepted"], cancellationToken);
            return;
        }

        actor.Act(chat.Messenger, created.Value.UserAccountId);
        await chat.SendAsync(chat.Text.Format("Verified", created.Value.DisplayName), new RemoveKeyboard(), cancellationToken);
        await OnChoiceAsync(chat, created.Value.UserAccountId!.Value, MenuData, cancellationToken);
    }

    /// <summary>Creates the verified person and gives them an account: the one a connect link named, an unverified
    /// account that has this very number (the first administrator, accounts from M1), or a new one without a
    /// password (ADR 0021 point 2).</summary>
    private async Task<Result<VerifiedPerson>> CreatePersonAsync(Chat chat, string mobile, string lastName, CancellationToken token)
    {
        var now = clock.GetUtcNow();
        var update = chat.Update;
        var conversation = await db.Conversations.SingleAsync(c => c.Messenger == chat.Messenger && c.ChatId == update.ChatId, token);
        if (conversation.ProvedMobile != mobile || await db.VerifiedPersons.AnyAsync(p => p.Mobile == mobile, token)
            || await OpenLinkAsync(chat.Messenger, update.SenderId, token) is not null)
        {
            return new DomainError(IdentityErrors.MobileAlreadyVerified);
        }

        var check = VerifiedPerson.Create(mobile, conversation.FirstName, lastName, now, VerificationMethod.Messenger);
        if (!check.IsSuccess)
        {
            return Result.Failure<VerifiedPerson>(check.Errors);
        }

        var person = check.Value;
        AccountInfo? account = null;
        if (conversation.ConnectUserId is { } target)
        {
            account = await users.FindAsync(target, token);
        }
        else if (await users.FindByLoginAsync(mobile, token) is { PhoneVerified: false } holder && holder.Phone == mobile
            && !await db.VerifiedPersons.AnyAsync(p => p.UserAccountId == holder.Id, token))
        {
            // Not an account whose verified person lost this number in a move: that one keeps its account apart.
            account = holder;
        }

        if (account is not null && await db.VerifiedPersons.AnyAsync(p => p.UserAccountId == account.Id, token))
        {
            return new DomainError(IdentityErrors.AccountAlreadyVerified);
        }

        long userId;
        if (account is not null)
        {
            var marked = await users.MarkVerifiedAsync(account.Id, mobile, person.DisplayName, token);
            if (!marked.IsSuccess)
            {
                return Result.Failure<VerifiedPerson>(marked.Errors);
            }

            userId = account.Id;
        }
        else
        {
            var made = await users.CreateVerifiedAsync(person.DisplayName, mobile, token);
            if (!made.IsSuccess)
            {
                return Result.Failure<VerifiedPerson>(made.Errors);
            }

            userId = made.Value;
        }

        person.AttachAccount(userId);
        db.VerifiedPersons.Add(person);
        await db.SaveAsync(token);
        db.MessengerAccounts.Add(MessengerAccount.Link(chat.Messenger, update.SenderId, update.ChatId, person.Id, mobile, now));
        conversation.Reset(now);
        actor.Act(chat.Messenger, userId);
        audit.Record("identity.verified", nameof(VerifiedPerson), person.Id, new
        {
            UserId = userId,
            Mobile = AccountRules.MaskPhone(mobile),
            Method = "Messenger",
            NewAccount = account is null,
        }, userId);
        await db.SaveAsync(token);
        return person;
    }

    /// <summary>The name the building records give for <paramref name="mobile"/>, when they agree on exactly one
    /// (ADR 0021 point 2). The sender proved holding the number, so they may see what was recorded for it.</summary>
    private async Task<(string First, string Last)?> SuggestedNameAsync(string mobile, CancellationToken cancellationToken)
    {
        var names = await db.Parties.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.Kind == PartyKind.Real && p.Mobile == mobile && p.FirstName != null && p.LastName != null)
            .Select(p => new { p.FirstName, p.LastName })
            .Distinct()
            .Take(2)
            .ToListAsync(cancellationToken);
        return names.Count == 1 ? (names[0].FirstName!, names[0].LastName!) : null;
    }

    private async Task ReplyAsync(Chat chat, VerifyOutcome outcome, string mobile, CancellationToken cancellationToken)
    {
        switch (outcome)
        {
            case VerifyOutcome.AskNames:
                var suggestion = await SuggestedNameAsync(mobile, cancellationToken);
                await chat.SendAsync(chat.Text["AskFirstName"], suggestion is null ? new RemoveKeyboard() : new SuggestionKeyboard([suggestion.Value.First]), cancellationToken);
                return;
            case VerifyOutcome.ConnectMismatch:
                await chat.AskContactAsync(chat.Text["ConnectMismatch"], cancellationToken);
                return;
            case VerifyOutcome.Refused:
                await chat.AskContactAsync(chat.Text["ContactNotAccepted"], cancellationToken);
                return;
            case VerifyOutcome.AskTotp:
                await chat.SendAsync(chat.Text["AskTotp"], new RemoveKeyboard(), cancellationToken);
                return;
            case VerifyOutcome.EnrolTotpFirst:
                await chat.SendAsync(chat.Text["EnrolTotpFirst"], new RemoveKeyboard(), cancellationToken);
                return;
        }

        var key = outcome switch
        {
            VerifyOutcome.NumberChanged => "NumberChanged",
            VerifyOutcome.Linked => "AccountVerified",
            _ => "AlreadyVerified",
        };
        await chat.SendAsync(chat.Text[key], new RemoveKeyboard(), cancellationToken);
        var link = await OpenLinkAsync(chat.Messenger, chat.Update.SenderId, cancellationToken);
        var userId = link is null ? null : await db.VerifiedPersons.Where(p => p.Id == link.PersonId).Select(p => p.UserAccountId).SingleAsync(cancellationToken);
        if (userId is { } id)
        {
            await OnChoiceAsync(chat, id, MenuData, cancellationToken);
        }
    }

    private async Task OnChoiceAsync(Chat chat, long userId, string choice, CancellationToken cancellationToken)
    {
        if (choice == InvitationsData)
        {
            await ListInvitationsAsync(chat, userId, cancellationToken);
        }
        else if (choice == SignInData || choice == ResetData)
        {
            await SendLinkAsync(chat, userId, choice == SignInData ? OneTimeLinkPurpose.SignIn : OneTimeLinkPurpose.PasswordReset, cancellationToken);
        }
        else if (TryParty(choice, AcceptPrefix, out var accepted))
        {
            var result = await invitations.AcceptAsync(userId, accepted, cancellationToken);
            var name = await BuildingNameAsync(accepted, cancellationToken);
            await chat.SendAsync(
                !result.IsSuccess ? chat.Text["InvitationClosed"]
                    : result.Value.Outcome == AcceptOutcome.Joined ? chat.Text.Format("Joined", name) : chat.Text.Format("JoinAwaiting", name),
                null,
                cancellationToken);
        }
        else if (TryParty(choice, DeclinePrefix, out var declined))
        {
            var result = await invitations.DeclineAsync(userId, declined, cancellationToken);
            await chat.SendAsync(
                result.IsSuccess ? chat.Text.Format("DeclinedInvitation", await BuildingNameAsync(declined, cancellationToken)) : chat.Text["InvitationClosed"],
                null,
                cancellationToken);
        }
        else
        {
            List<IReadOnlyList<Choice>> rows =
            [
                [new Choice(chat.Text["MenuInvitations"], InvitationsData)],
                [new Choice(chat.Text["MenuSignIn"], SignInData)],
                [new Choice(chat.Text["MenuReset"], ResetData)],
            ];
            if (site.PublicBaseUrl is { } baseUrl)
            {
                // Buildings are created on the site (R-0021 FR-12); the bot only links there.
                rows.Add([new Choice(chat.Text["MenuNewBuilding"], Url: new Uri(baseUrl, NewBuildingPath))]);
            }

            await chat.SendAsync(chat.Text["Menu"], new ChoiceKeyboard(rows), cancellationToken);
        }
    }

    private async Task ListInvitationsAsync(Chat chat, long userId, CancellationToken cancellationToken)
    {
        var listed = await invitations.ListAsync(userId, cancellationToken);
        if (!listed.IsSuccess || listed.Value.Count == 0)
        {
            await chat.SendAsync(chat.Text["NoInvitations"], null, cancellationToken);
            return;
        }

        foreach (var item in listed.Value)
        {
            var roles = string.Join(chat.Text.IsPersian ? "، " : ", ", item.Roles.Select(r => chat.Text["Role." + r]));
            var body = chat.Text.Format("Invitation", item.BuildingName, roles, $"{item.RecordedFirstName} {item.RecordedLastName}".Trim());
            if (item.State == InvitationState.AwaitingConfirmation)
            {
                await chat.SendAsync(body + "\n" + chat.Text["InvitationAwaiting"], null, cancellationToken);
                continue;
            }

            var id = item.PartyId.ToString(CultureInfo.InvariantCulture);
            await chat.SendAsync(body, new ChoiceKeyboard(
            [
                [new Choice(chat.Text["Accept"], AcceptPrefix + id), new Choice(chat.Text["Decline"], DeclinePrefix + id)],
            ]), cancellationToken);
        }
    }

    /// <summary>Sends a sign-in or reset link at once. The token travels in the URL fragment and is never stored in
    /// the outbox; a link lost in transit is asked for again. A sign-in link replaces the password only: the site still
    /// asks an account with TOTP for its code.</summary>
    private async Task SendLinkAsync(Chat chat, long userId, OneTimeLinkPurpose purpose, CancellationToken cancellationToken)
    {
        if (site.PublicBaseUrl is not { } baseUrl)
        {
            await chat.SendAsync(chat.Text["SiteNotConfigured"], null, cancellationToken);
            return;
        }

        var (token, _) = await links.IssueAsync(userId, purpose, cancellationToken);
        await db.SaveAsync(cancellationToken);
        var path = purpose == OneTimeLinkPurpose.SignIn ? SignInPath : ResetPath;
        var url = new Uri(baseUrl, $"{path}#token={token}");
        await chat.SendAsync(
            chat.Text[purpose == OneTimeLinkPurpose.SignIn ? "SignInLink" : "ResetLink"],
            new ChoiceKeyboard([[new Choice(chat.Text["OpenSite"], Url: url)]]),
            cancellationToken);
    }

    /// <summary>The client pages that redeem the links.</summary>
    public const string SignInPath = "link/sign-in";

    public const string ResetPath = "link/reset";

    /// <summary>The name of the record's building, read across buildings for the person's own invitation.</summary>
    private async Task<string> BuildingNameAsync(long partyId, CancellationToken cancellationToken) =>
        await db.Parties.IgnoreQueryFilters().AsNoTracking().Where(p => p.Id == partyId)
            .Join(db.Buildings.IgnoreQueryFilters().AsNoTracking(), p => p.TenantId, b => b.TenantId, (p, b) => b.Name)
            .FirstOrDefaultAsync(cancellationToken) ?? "";

    private static bool TryParty(string choice, string prefix, out long partyId)
    {
        partyId = 0;
        return choice.StartsWith(prefix, StringComparison.Ordinal)
            && long.TryParse(choice.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out partyId);
    }

    /// <summary>A shared phone number in the accounts' form. Bale sends <c>98…</c> without <c>+</c> (spike); a number
    /// that already starts with <c>+</c> or <c>0</c> is read as typed.</summary>
    public static string? NormalizeShared(string? phone)
    {
        var text = phone?.Trim() ?? "";
        if (text.Length > 0 && char.IsAsciiDigit(text[0]) && text[0] != '0')
        {
            text = "+" + text;
        }

        return AccountRules.NormalizePhone(text);
    }

    /// <summary>The chat of the update being handled, with its language.</summary>
    private sealed record Chat(IMessengerChannel Channel, Messenger Messenger, IncomingUpdate Update, BotText Text)
    {
        public Task<ChannelResult<bool>> SendAsync(string text, Keyboard? keyboard, CancellationToken cancellationToken) =>
            Channel.SendAsync(new OutgoingMessage(Update.ChatId, text, keyboard), cancellationToken);

        public Task<ChannelResult<bool>> AskContactAsync(string text, CancellationToken cancellationToken) =>
            SendAsync(text, new ContactRequestKeyboard(Text["ShareContactButton"]), cancellationToken);
    }
}
