using BuildingHub.Application.Common;
using BuildingHub.Application.Support;
using BuildingHub.Application.Tenancy;
using BuildingHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using SubscriptionState = BuildingHub.Domain.Billing.SubscriptionState;

namespace BuildingHub.Application.Billing;

/// <summary>
/// The daily subscription check (R-0026 FR-1b, FR-6; owner's decision at the start of step T.5): starts the trials of
/// buildings that reached the free limit, and reminds the managers 14, 7 and 1 days before the end of the trial or the
/// last period, each once, through the platform bot and by email. Run by a background service until the job runner of
/// step 1.7 takes it over. Each building is checked in its own transaction, so one failure does not hold up the rest.
/// </summary>
public sealed class SubscriptionReminders(IAppDb db, BillingStatus billing, TenantScope scope, SupportNotices notices)
{
    /// <summary>Checks every active building; returns how many reminders were sent.</summary>
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var buildings = await db.Tenants.AsNoTracking()
            .Where(t => t.Status == TenantStatus.Active)
            .OrderBy(t => t.Id)
            .Select(t => t.Id)
            .ToListAsync(cancellationToken);
        var sent = 0;
        foreach (var tenantId in buildings)
        {
            Domain.Common.Result<bool> reminded;
            try
            {
                reminded = await db.InTransactionAsync(token => CheckAsync(tenantId, token), cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                // The building's subscription changed at the same moment; the next check sees it.
                notices.Reset();
                continue;
            }

            if (reminded.IsSuccess && reminded.Value)
            {
                sent++;
                await notices.SendEmailsAsync(cancellationToken);
            }

            notices.Reset();
        }

        return sent;
    }

    private async Task<Domain.Common.Result<bool>> CheckAsync(long tenantId, CancellationToken token)
    {
        notices.Reset();
        using (scope.Visit(tenantId))
        {
            await billing.StartTrialIfDueAsync(tenantId, token);
            var subscription = await db.Subscriptions.SingleOrDefaultAsync(token);
            if (subscription is null)
            {
                await db.SaveAsync(token);
                return false;
            }

            var settings = await billing.SettingsAsync(token);
            var today = billing.Today;
            var status = subscription.Evaluate(settings, await billing.ActiveApartmentsAsync(tenantId, token), today);
            var due = status.State is SubscriptionState.Trial or SubscriptionState.Active && status.CoveredThrough is { } end
                ? subscription.DueReminder(end, today)
                : null;
            if (due is { } days)
            {
                subscription.MarkReminded(status.CoveredThrough!.Value, days);
                var left = status.CoveredThrough.Value.DayNumber - today.DayNumber;
                await notices.NotifyAsync(
                    await notices.ManagersAsync(tenantId, null, token),
                    "SubscriptionSubject",
                    [],
                    "SubscriptionEnding",
                    [left, Subscriptions.FormatDate(settings.MonthBasis, status.CoveredThrough.Value)],
                    token);
            }

            await db.SaveAsync(token);
            return due is not null;
        }
    }
}
