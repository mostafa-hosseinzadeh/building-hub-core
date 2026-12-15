using BuildingHub.Domain.Tenancy;

namespace BuildingHub.Domain.Tests.Tenancy;

public sealed class MembershipTests
{
    [Fact]
    public void A_membership_reports_whether_its_status_changed()
    {
        var membership = Membership.Start(7, MembershipStatus.Invited);

        Assert.False(membership.IsActive);
        Assert.True(membership.MoveTo(MembershipStatus.Active));
        Assert.True(membership.IsActive);
        Assert.False(membership.MoveTo(MembershipStatus.Active));
        Assert.True(membership.MoveTo(MembershipStatus.Removed));
        Assert.Equal(MembershipStatus.Removed, membership.Status);
    }
}
