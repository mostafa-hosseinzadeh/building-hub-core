using BuildingHub.Application.Access;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.Billing;
using BuildingHub.Domain.Billing;
using Microsoft.EntityFrameworkCore;
using SubscriptionState = BuildingHub.Domain.Billing.SubscriptionState;

namespace BuildingHub.Application.Billing;

/// <summary>
/// A building's subscription today (R-0026 FR-6 to FR-8), for the read-only gate, the banner and the pages, and the
/// start of a trial that was waiting for the building to reach the free limit (FR-1b). Days are platform days
/// (<see cref="UserRoles.PlatformDate"/>), the same for every building.
/// </summary>
public sealed class BillingStatus(IAppDb db, TimeProvider clock)
{
    public DateOnly Today => UserRoles.PlatformDate(clock.GetUtcNow());

    /// <summary>The settings row, created by the migration.</summary>
    public Task<BillingSettings> SettingsAsync(CancellationToken cancellationToken) =>
        db.BillingSettings.AsNoTracking().SingleAsync(cancellationToken);

    public Task<int> ActiveApartmentsAsync(long tenantId, CancellationToken cancellationToken) =>
        db.Apartments.IgnoreQueryFilters().AsNoTracking().CountAsync(a => a.TenantId == tenantId && a.IsActive, cancellationToken);

    /// <summary>The building's subscription row, or a new one when the building has none yet.</summary>
    public async Task<Subscription> SubscriptionAsync(long tenantId, bool tracked, CancellationToken cancellationToken)
    {
        var rows = db.Subscriptions.IgnoreQueryFilters().Where(s => s.TenantId == tenantId);
        return await (tracked ? rows : rows.AsNoTracking()).SingleOrDefaultAsync(cancellationToken) ?? Subscription.Create();
    }

    public async Task<SubscriptionStatus> EvaluateAsync(long tenantId, CancellationToken cancellationToken)
    {
        var settings = await SettingsAsync(cancellationToken);
        var subscription = await SubscriptionAsync(tenantId, tracked: false, cancellationToken);
        return subscription.Evaluate(settings, await ActiveApartmentsAsync(tenantId, cancellationToken), Today);
    }

    /// <summary>Starts the building's trial when it is not free and the trial has not started (FR-1b, FR-3); the
    /// caller saves. Runs in the building of the request, after a change of its apartments, and from the daily check.</summary>
    public async Task<bool> StartTrialIfDueAsync(long tenantId, CancellationToken cancellationToken)
    {
        var settings = await SettingsAsync(cancellationToken);
        if (settings.FreeBelowApartments is { } limit && await ActiveApartmentsAsync(tenantId, cancellationToken) < limit)
        {
            return false;
        }

        var subscription = await db.Subscriptions.IgnoreQueryFilters().SingleOrDefaultAsync(s => s.TenantId == tenantId, cancellationToken);
        return subscription is not null && subscription.StartTrial(Today, settings.TrialDays);
    }

    /// <summary>The banner for a member of the building: the manager from 14 days before the end and in grace, every
    /// member once unpaid (FR-6 to FR-8).</summary>
    public static SubscriptionNotice? Notice(SubscriptionStatus status, bool manager)
    {
        ArgumentNullException.ThrowIfNull(status);
        var show = status.State switch
        {
            SubscriptionState.Unpaid => true,
            SubscriptionState.Grace => manager,
            SubscriptionState.Trial or SubscriptionState.Active => manager && status.DaysLeft <= Subscription.ReminderDays[0],
            _ => false,
        };
        if (!show)
        {
            return null;
        }

        var endsOn = status.State == SubscriptionState.Grace ? status.GraceEndsOn : status.CoveredThrough;
        return new SubscriptionNotice((Contracts.Billing.SubscriptionState)(int)status.State, endsOn, status.DaysLeft);
    }

    public static SubscriptionStatusItem Item(SubscriptionStatus status)
    {
        ArgumentNullException.ThrowIfNull(status);
        return new SubscriptionStatusItem(
            (Contracts.Billing.SubscriptionState)(int)status.State,
            status.TrialEndsOn,
            status.PaidThrough,
            status.CoveredThrough,
            status.GraceEndsOn,
            status.DaysLeft);
    }
}
