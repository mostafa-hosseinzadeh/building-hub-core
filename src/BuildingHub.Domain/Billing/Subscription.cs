using BuildingHub.Domain.Common;

namespace BuildingHub.Domain.Billing;

/// <summary>Where a building's subscription stands on a day (R-0026 FR-6 to FR-8).</summary>
public enum SubscriptionState
{
    /// <summary>The administrator does not require a subscription, for the installation or for this building (FR-2).</summary>
    NotRequired,

    /// <summary>Fewer active apartments than the free limit (FR-1b).</summary>
    Free,

    Trial,

    /// <summary>Inside an accepted period.</summary>
    Active,

    /// <summary>After the end of the trial or the last period, inside the grace days (FR-7): the manager sees a banner.</summary>
    Grace,

    /// <summary>After the grace days (FR-8): the building is read-only but for the manager's claims, tickets and export.</summary>
    Unpaid,
}

/// <summary>A building's subscription on one day. <c>CoveredThrough</c> is the last day of the trial or of the last
/// accepted period, whichever is later; <c>GraceEndsOn</c> the last day of grace; <c>DaysLeft</c> the days from today
/// to the end of the current state (0 on its last day), or null while nothing ends.</summary>
public sealed record SubscriptionStatus(SubscriptionState State, DateOnly? TrialEndsOn, DateOnly? PaidThrough, DateOnly? CoveredThrough, DateOnly? GraceEndsOn, int? DaysLeft)
{
    /// <summary>Every write but the manager's claims, tickets and export is refused (FR-8).</summary>
    public bool IsReadOnly => State == SubscriptionState.Unpaid;
}

/// <summary>
/// A building's subscription (<c>Billing.Subscription</c>, R-0026): one row per building, created with it. It keeps the
/// administrator's per-building requirement (FR-2), the trial (FR-3), the last day covered by accepted periods, and
/// which reminder was sent last (FR-6). The trial starts when the building is created, or, for a building below the free
/// limit, when it reaches the limit (FR-1b); until then <see cref="TrialStartedOn"/> is null. Building-owned.
/// </summary>
public sealed class Subscription : TrackedEntity, ITenantOwned
{
    /// <summary>The days before the end at which the manager is reminded (FR-6).</summary>
    public static readonly IReadOnlyList<int> ReminderDays = [14, 7, 1];

    private Subscription()
    {
    }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    /// <summary>The administrator's choice for this building; null follows the installation's setting (FR-2).</summary>
    public bool? Required { get; private set; }

    public DateOnly? TrialStartedOn { get; private set; }

    public DateOnly? TrialEndsOn { get; private set; }

    /// <summary>The last day of the last accepted period; null before the first.</summary>
    public DateOnly? PaidThrough { get; private set; }

    /// <summary>The end date the last reminder was about, and how many days before it was sent (FR-6); a new end date
    /// starts the reminders again.</summary>
    public DateOnly? RemindedFor { get; private set; }

    public int? RemindedDaysBefore { get; private set; }

    public static Subscription Create() => new();

    /// <summary>Starts the trial on <paramref name="today"/> unless it started already.</summary>
    public bool StartTrial(DateOnly today, int trialDays)
    {
        if (TrialStartedOn is not null)
        {
            return false;
        }

        TrialStartedOn = today;
        TrialEndsOn = today.AddDays(trialDays - 1);
        return true;
    }

    /// <summary>The administrator lengthens or shortens the trial to end on <paramref name="endsOn"/> (FR-3); a trial
    /// that has not started starts today.</summary>
    public Result<bool> SetTrialEnd(DateOnly endsOn, DateOnly today)
    {
        var start = TrialStartedOn ?? today;
        if (endsOn < start.AddDays(-1))
        {
            return new DomainError(TextRules.InvalidFormat, "trialEndsOn");
        }

        TrialStartedOn = start;
        TrialEndsOn = endsOn;
        return true;
    }

    public void SetRequired(bool? required) => Required = required;

    /// <summary>An accepted period covers the building up to <paramref name="endsOn"/>.</summary>
    public void CoverThrough(DateOnly endsOn)
    {
        if (PaidThrough is null || endsOn > PaidThrough)
        {
            PaidThrough = endsOn;
        }
    }

    /// <summary>The reminder due today for the end <paramref name="coveredThrough"/>, if one is (FR-6): the smallest of
    /// <see cref="ReminderDays"/> that is at least the days left and smaller than the last one sent for this end. A
    /// check that was missed for some days sends one reminder, not several.</summary>
    public int? DueReminder(DateOnly coveredThrough, DateOnly today)
    {
        var left = coveredThrough.DayNumber - today.DayNumber;
        if (left < 0)
        {
            return null;
        }

        var sentBefore = RemindedFor == coveredThrough ? RemindedDaysBefore : null;
        int? due = null;
        foreach (var days in ReminderDays)
        {
            if (left <= days && (sentBefore is null || days < sentBefore))
            {
                due = days;
            }
        }

        return due;
    }

    public void MarkReminded(DateOnly coveredThrough, int daysBefore)
    {
        RemindedFor = coveredThrough;
        RemindedDaysBefore = daysBefore;
    }

    /// <summary>
    /// Where the subscription stands on <paramref name="today"/>. A trial that has not started, in a building that is
    /// not free, counts as starting today, so a building is never locked because its trial was not started yet.
    /// </summary>
    public SubscriptionStatus Evaluate(BillingSettings settings, int activeApartments, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (!(Required ?? settings.SubscriptionRequired))
        {
            return new SubscriptionStatus(SubscriptionState.NotRequired, TrialEndsOn, PaidThrough, null, null, null);
        }

        if (settings.FreeBelowApartments is { } limit && activeApartments < limit)
        {
            return new SubscriptionStatus(SubscriptionState.Free, TrialEndsOn, PaidThrough, null, null, null);
        }

        var trialEnd = TrialEndsOn ?? today.AddDays(settings.TrialDays - 1);
        var covered = PaidThrough is { } paid && paid > trialEnd ? paid : trialEnd;
        var graceEnd = covered.AddDays(settings.GraceDays);
        // A period accepted during the trial starts after it, so the trial comes first.
        var state = trialEnd >= today ? SubscriptionState.Trial
            : PaidThrough is { } through && through >= today ? SubscriptionState.Active
            : graceEnd >= today ? SubscriptionState.Grace
            : SubscriptionState.Unpaid;
        int? left = state switch
        {
            SubscriptionState.Active or SubscriptionState.Trial => covered.DayNumber - today.DayNumber,
            SubscriptionState.Grace => graceEnd.DayNumber - today.DayNumber,
            _ => null,
        };
        return new SubscriptionStatus(state, trialEnd, PaidThrough, covered, graceEnd, left);
    }
}
