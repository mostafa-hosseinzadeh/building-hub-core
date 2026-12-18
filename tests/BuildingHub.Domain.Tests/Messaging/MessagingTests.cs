using BuildingHub.Domain.Access;
using BuildingHub.Domain.Identity;
using BuildingHub.Domain.Messaging;
using BuildingHub.Domain.Platform;

namespace BuildingHub.Domain.Tests.Messaging;

public sealed class MessagingTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_one_time_link_is_random_hashed_and_lasts_15_minutes()
    {
        var (link, token) = OneTimeLink.Issue(7, OneTimeLinkPurpose.SignIn, Now);
        var (_, other) = OneTimeLink.Issue(7, OneTimeLinkPurpose.SignIn, Now);

        Assert.Equal(OneTimeLink.TokenLength, token.Length);
        Assert.NotEqual(token, other);
        Assert.Equal(link.TokenHash, OneTimeLink.HashOf(token));
        Assert.DoesNotContain(token, link.TokenHash, StringComparison.Ordinal);
        Assert.True(link.CanBeUsed(Now + OneTimeLink.Lifetime - TimeSpan.FromSeconds(1)));
        Assert.False(link.CanBeUsed(Now + OneTimeLink.Lifetime));
        link.Use(Now);
        Assert.False(link.CanBeUsed(Now));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("short")]
    [InlineData("0123456789012345678901234567890123456789+/=")]
    public void Text_that_cannot_be_a_token_has_no_hash(string? token) =>
        Assert.Null(OneTimeLink.HashOf(token));

    [Fact]
    public void A_refused_chat_gives_up_at_once_and_other_failures_back_off()
    {
        var refused = OutboundMessage.Queue(Messenger.Bale, 1, "notice", Now);
        refused.MarkFailed(Now, "403", permanent: true, retryAfter: null);
        Assert.Equal((OutboundStatus.Failed, null), (refused.Status, refused.Text));

        var later = OutboundMessage.Queue(Messenger.Bale, 1, "notice", Now);
        later.MarkFailed(Now, "502", permanent: false, retryAfter: null);
        Assert.Equal(Now + TimeSpan.FromSeconds(30), later.NextAttemptAt);
        later.MarkFailed(Now, "502", permanent: false, retryAfter: null);
        Assert.Equal(Now + TimeSpan.FromSeconds(60), later.NextAttemptAt);
        later.MarkFailed(Now, "429", permanent: false, retryAfter: TimeSpan.FromSeconds(7));
        Assert.Equal(Now + TimeSpan.FromSeconds(7), later.NextAttemptAt);
        for (var i = later.Attempts; i < OutboundMessage.MaxAttempts; i++)
        {
            later.MarkFailed(Now, "502", permanent: false, retryAfter: null);
        }

        Assert.Equal(OutboundStatus.Failed, later.Status);

        var sent = OutboundMessage.Queue(Messenger.Bale, 1, "notice", Now);
        sent.MarkSent(Now);
        Assert.Equal((OutboundStatus.Sent, null, (DateTimeOffset?)Now), (sent.Status, sent.Text, sent.SentAt));
    }

    [Fact]
    public void A_moved_number_leaves_the_person_without_a_mobile_until_a_new_one_is_verified()
    {
        var person = VerifiedPerson.Create("+989120000601", "Sample", "Person", Now).Value;

        person.ReleaseMobile(Now);
        Assert.Equal((null, (DateTimeOffset?)Now), (person.Mobile, person.MobileReleasedAt));

        person.VerifyMobile("+989120000602", Now.AddDays(1), VerificationMethod.Messenger);
        Assert.Equal(("+989120000602", (DateTimeOffset?)null, Now.AddDays(1)), (person.Mobile, person.MobileReleasedAt, person.VerifiedAt));
    }

    [Fact]
    public void A_stale_step_starts_over_and_a_link_ends_once()
    {
        var conversation = new Conversation(Messenger.Bale, 1, 1);
        conversation.AskFirstName("+989120000601", Now);
        Assert.False(conversation.IsStale(Now + Conversation.StepLifetime));
        Assert.True(conversation.IsStale(Now + Conversation.StepLifetime + TimeSpan.FromSeconds(1)));

        var link = MessengerAccount.Link(Messenger.Bale, 1, 1, 9, "+989120000601", Now);
        link.End(Now.AddDays(1));
        link.End(Now.AddDays(2));
        Assert.Equal(Now.AddDays(1), link.EndedAt);
    }

    [Fact]
    public void A_merge_is_decided_once_and_the_merged_person_gives_up_the_mobile()
    {
        var merge = PersonMerge.Request(1, 2, 7, Now);
        Assert.True(merge.IsPending);
        merge.Decide(true, 9, Now.AddHours(1));
        Assert.Equal((PersonMergeStatus.Approved, (long?)9, (DateTimeOffset?)Now.AddHours(1)), (merge.Status, merge.DecidedByUserId, merge.DecidedAt));
        Assert.Throws<InvalidOperationException>(() => merge.Decide(false, 9, Now));

        var person = VerifiedPerson.Create("+989120000701", "Sample", "Merged", Now).Value;
        person.MergeInto(5, Now);
        Assert.Equal((null, (long?)5, (DateTimeOffset?)Now), (person.Mobile, person.MergedIntoId, person.MobileReleasedAt));
    }

    [Fact]
    public void The_totp_and_merge_steps_keep_what_the_bot_needs_next()
    {
        var conversation = new Conversation(Messenger.Bale, 1, 1);
        conversation.Connect(42, Now);
        conversation.AskTotp("+989120000702", Now);
        Assert.Equal((ConversationStep.AwaitingTotp, "+989120000702", (long?)42), (conversation.Step, conversation.ProvedMobile, conversation.ConnectUserId));

        conversation.AskMerge(43, Now);
        Assert.Equal((ConversationStep.AwaitingMergeConfirmation, null, (long?)43), (conversation.Step, conversation.ProvedMobile, conversation.ConnectUserId));
    }

    [Theory]
    [InlineData("123 456", "123456")]
    [InlineData("۱۲۳-۴۵۶", "123456")]
    [InlineData("١٢٣٤٥٦", "123456")]
    [InlineData(null, "")]
    public void Typed_codes_are_read_with_any_digits(string? typed, string read) =>
        Assert.Equal(read, AccountRules.NormalizeCode(typed));

    [Theory]
    [InlineData(null, 3)]
    [InlineData(0, 0)]
    [InlineData(1000, 1000)]
    public void The_platform_limits_the_buildings_one_user_creates(int? given, int kept)
    {
        // The one row is created by the migration; the domain has no public constructor for it.
        var settings = (PlatformSettings)Activator.CreateInstance(typeof(PlatformSettings), nonPublic: true)!;
        Assert.True(settings.Update(60, Messenger.Bale, null, given).IsSuccess);
        Assert.Equal(kept, settings.MaxBuildingsPerUser);
        Assert.False(settings.Update(60, Messenger.Bale, null, 1001).IsSuccess);
        Assert.False(settings.Update(60, Messenger.Bale, null, -1).IsSuccess);
    }
}
