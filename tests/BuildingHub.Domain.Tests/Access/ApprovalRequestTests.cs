using BuildingHub.Domain.Access;

namespace BuildingHub.Domain.Tests.Access;

/// <summary>What an approval in the bot is good for, and for how long (R-0021 FR-16).</summary>
public sealed class ApprovalRequestTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 8, 0, 0, TimeSpan.Zero);
    private static readonly ApprovalBinding Close = new(1, Guid.Parse("7b0c3c1e-6a53-4b8a-9b53-000000000001"), ApprovalPurpose.CloseFiscalYear, 10, 100);

    [Fact]
    [Trait("AC", "R-0021.AC-11")]
    public void An_approval_counts_only_for_the_same_user_session_purpose_building_and_target()
    {
        var approval = Approved(Close, Now);

        Assert.True(approval.CanBeUsedFor(Close, Now));
        Assert.All(
            new[]
            {
                Close with { UserId = 2 },
                Close with { SessionId = Guid.NewGuid() },
                Close with { Purpose = ApprovalPurpose.ReopenFiscalYear },
                Close with { TenantId = 11 },
                Close with { TargetId = 101 },
                Close with { TargetId = null },
            },
            other => Assert.False(approval.CanBeUsedFor(other, Now)));

        approval.Use(Now);
        Assert.False(approval.CanBeUsedFor(Close, Now));
    }

    [Fact]
    public void A_request_is_answered_within_five_minutes_and_its_last_answer_is_still_usable_for_a_minute()
    {
        var last = Now + ApprovalRequest.Lifetime - TimeSpan.FromSeconds(1);
        var request = ApprovalRequest.Create(Close, 5, null, Now);
        Assert.False(request.CanBeUsedFor(Close, Now));
        Assert.True(request.CanBeAnswered(last));
        Assert.False(request.CanBeAnswered(Now + ApprovalRequest.Lifetime));

        var late = Approved(Close, last);
        Assert.False(late.CanBeAnswered(last));
        Assert.True(late.IsApproved(last + TimeSpan.FromSeconds(59)));
        Assert.False(late.IsApproved(last + ApprovalRequest.UseWithin));

        // An early answer lasts as long as the request.
        Assert.True(Approved(Close, Now).IsApproved(last));
        Assert.False(Approved(Close, Now).IsApproved(Now + ApprovalRequest.Lifetime));
    }

    [Fact]
    public void A_rejected_or_replaced_request_is_never_usable()
    {
        var rejected = ApprovalRequest.Create(Close, 5, null, Now);
        rejected.Answer(approved: false, Now);
        var replaced = Approved(Close, Now);
        replaced.Revoke();

        Assert.False(rejected.CanBeUsedFor(Close, Now));
        Assert.False(rejected.CanBeAnswered(Now));
        Assert.False(replaced.CanBeUsedFor(Close, Now));
    }

    [Fact]
    public void Only_a_sign_in_has_a_number()
    {
        Assert.Throws<ArgumentException>(() => ApprovalRequest.Create(Close, 5, 42, Now));
        Assert.Throws<ArgumentException>(() => ApprovalRequest.Create(new ApprovalBinding(1, Guid.NewGuid(), ApprovalPurpose.SignIn), 5, null, Now));
    }

    private static ApprovalRequest Approved(ApprovalBinding binding, DateTimeOffset answeredAt)
    {
        var request = ApprovalRequest.Create(binding, 5, null, Now);
        request.Answer(approved: true, answeredAt);
        return request;
    }
}
