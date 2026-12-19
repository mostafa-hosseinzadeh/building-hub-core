using BuildingHub.Domain.Common;
using BuildingHub.Domain.Tenancy;

namespace BuildingHub.Domain.Tests.Tenancy;

/// <summary>Suspension's read-only period (R-0023 FR-10).</summary>
public sealed class TenantTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_suspended_building_is_read_only_for_30_days_by_default_and_then_closed()
    {
        var tenant = Tenant.Create();

        Assert.True(tenant.Suspend("Unpaid", null, Now).IsSuccess);

        Assert.Equal((Now, Now.AddDays(30)), (tenant.SuspendedAt, tenant.ReadOnlyUntil));
        Assert.Equal((true, false), (tenant.IsReadOnlyAt(Now.AddDays(30).AddTicks(-1)), tenant.IsClosedAt(Now.AddDays(30).AddTicks(-1))));
        Assert.Equal((false, true), (tenant.IsReadOnlyAt(Now.AddDays(30)), tenant.IsClosedAt(Now.AddDays(30))));
    }

    [Fact]
    public void The_read_only_period_is_set_at_suspension_and_changed_from_the_day_of_suspension()
    {
        var tenant = Tenant.Create();
        tenant.Suspend("Unpaid", 0, Now);
        Assert.True(tenant.IsClosedAt(Now));

        Assert.True(tenant.ChangeReadOnlyPeriod(10).IsSuccess);

        Assert.Equal(Now.AddDays(10), tenant.ReadOnlyUntil);
        Assert.True(tenant.IsReadOnlyAt(Now.AddDays(9)));
        Assert.Equal(TextRules.InvalidFormat, tenant.ChangeReadOnlyPeriod(366).Errors.Single().Code);
        Assert.Equal(TextRules.InvalidFormat, Tenant.Create().Suspend("Unpaid", -1, Now).Errors.Single().Code);
        Assert.Equal(TenantErrors.StatusChangeNotAllowed, Tenant.Create().ChangeReadOnlyPeriod(10).Errors.Single().Code);
    }

    [Fact]
    public void Reactivating_or_archiving_clears_the_suspension()
    {
        var tenant = Tenant.Create();
        tenant.Suspend("Unpaid", null, Now);
        tenant.Reactivate();
        Assert.Equal((null, null, null), (tenant.StatusReason, tenant.SuspendedAt, tenant.ReadOnlyUntil));

        tenant.Suspend("Unpaid", null, Now);
        tenant.Archive(1, Now);
        Assert.Equal(((DateTimeOffset?)null, (DateTimeOffset?)null), (tenant.SuspendedAt, tenant.ReadOnlyUntil));
        Assert.Equal((true, false), (tenant.IsReadOnlyAt(Now), tenant.IsClosedAt(Now)));
    }
}
