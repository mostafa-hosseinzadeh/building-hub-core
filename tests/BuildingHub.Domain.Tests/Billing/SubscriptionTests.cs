using BuildingHub.Domain.Billing;
using BuildingHub.Domain.Calendar;
using BuildingHub.Domain.Common;

namespace BuildingHub.Domain.Tests.Billing;

/// <summary>Subscription periods, fees, states and reminders (R-0026 FR-1 to FR-8, AC-1, AC-2b, AC-3).</summary>
public sealed class SubscriptionTests
{
    private static readonly DateOnly Today = Jalali(1405, 7, 15);
    private static readonly DateTimeOffset Now = new(2026, 10, 7, 8, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(1405, 7, 15, 1, 1405, 8, 14)]
    [InlineData(1405, 6, 31, 1, 1405, 7, 29)]
    [InlineData(1405, 1, 1, 3, 1405, 3, 31)]
    [InlineData(1405, 12, 10, 1, 1406, 1, 9)]
    [InlineData(1405, 7, 15, 12, 1406, 7, 14)]
    public void Jalali_periods_end_the_day_before_the_same_day_months_later(int year, int month, int day, int months, int endYear, int endMonth, int endDay) =>
        Assert.Equal(Jalali(endYear, endMonth, endDay), BillingCalendar.LastDay(MonthBasis.Jalali, Jalali(year, month, day), months));

    [Fact]
    public void Gregorian_periods_count_gregorian_months()
    {
        Assert.Equal(new DateOnly(2027, 2, 27), BillingCalendar.LastDay(MonthBasis.Gregorian, new DateOnly(2027, 1, 28), 1));
        Assert.Equal(new DateOnly(2027, 2, 27), BillingCalendar.LastDay(MonthBasis.Gregorian, new DateOnly(2027, 1, 31), 1));
        Assert.Equal(new DateOnly(2027, 3, 31), BillingCalendar.LastDay(MonthBasis.Gregorian, new DateOnly(2027, 1, 1), 3));
    }

    [Fact]
    public void The_fee_is_the_price_per_apartment_and_month_times_apartments_and_months()
    {
        // AC-2b: 100,000 IRR per apartment per month, 24 apartments, a quarter.
        var quarter = SubscriptionPrice.Set(PeriodKind.Quarterly, 100_000, true, Today, 1).Value;
        Assert.Equal(Money.FromRials(7_200_000), quarter.Fee(24));

        Assert.False(SubscriptionPrice.Set(PeriodKind.Monthly, 0, true, Today, 1).IsSuccess);
        Assert.True(SubscriptionPrice.Set(PeriodKind.Monthly, 0, false, Today, 1).IsSuccess);
        Assert.False(SubscriptionPrice.Set(PeriodKind.Monthly, -1, false, Today, 1).IsSuccess);
    }

    [Fact]
    public void A_building_below_the_free_limit_needs_no_subscription_until_it_reaches_it()
    {
        var settings = Settings(freeBelow: 10);
        var subscription = Subscription.Create();

        // AC-2b: 9 apartments need no subscription.
        Assert.Equal(SubscriptionState.Free, subscription.Evaluate(settings, 9, Today).State);

        // At the limit, the trial counts from today even before it is stored.
        var reached = subscription.Evaluate(settings, 10, Today);
        Assert.Equal(SubscriptionState.Trial, reached.State);
        Assert.Equal(Today.AddDays(29), reached.CoveredThrough);
        Assert.Equal(29, reached.DaysLeft);
        Assert.True(subscription.StartTrial(Today, settings.TrialDays));
        Assert.False(subscription.StartTrial(Today.AddDays(3), settings.TrialDays));
        Assert.Equal(Today.AddDays(29), subscription.TrialEndsOn);
    }

    [Fact]
    public void Trial_then_grace_then_unpaid_and_a_period_makes_it_active_again()
    {
        var settings = Settings();
        var subscription = Subscription.Create();
        subscription.StartTrial(Today, settings.TrialDays);
        var trialEnd = Today.AddDays(29);

        Assert.Equal(SubscriptionState.Trial, subscription.Evaluate(settings, 24, trialEnd).State);
        var grace = subscription.Evaluate(settings, 24, trialEnd.AddDays(7));
        Assert.Equal((SubscriptionState.Grace, 0), (grace.State, grace.DaysLeft));
        Assert.False(grace.IsReadOnly);

        // AC-1: eight days after the end with the default seven days of grace, the building is read-only.
        var unpaid = subscription.Evaluate(settings, 24, trialEnd.AddDays(8));
        Assert.Equal(SubscriptionState.Unpaid, unpaid.State);
        Assert.True(unpaid.IsReadOnly);

        subscription.CoverThrough(trialEnd.AddDays(40));
        var active = subscription.Evaluate(settings, 24, trialEnd.AddDays(8));
        Assert.Equal((SubscriptionState.Active, 32), (active.State, active.DaysLeft));

        subscription.SetRequired(false);
        Assert.Equal(SubscriptionState.NotRequired, subscription.Evaluate(settings, 24, trialEnd.AddDays(100)).State);
    }

    [Fact]
    public void An_accepted_period_starts_after_the_current_one_or_on_the_claims_start()
    {
        var price = SubscriptionPrice.Set(PeriodKind.Quarterly, 100_000, true, Today, 1).Value;
        var claim = SubscriptionClaim.Register(price, 24, 7_200_000, Today, "Ref-0001", null, 5, 2, Today, Now).Value;
        Assert.Equal(Money.FromRials(7_200_000), claim.Fee);

        // AC-3: ten days of the current period remain, so the new one starts after them.
        var later = SubscriptionPeriod.For(claim, Today.AddDays(9), MonthBasis.Jalali, 1, Now);
        Assert.Equal(Today.AddDays(10), later.StartsOn);
        Assert.Equal(BillingCalendar.LastDay(MonthBasis.Jalali, Today.AddDays(10), 3), later.EndsOn);

        // After a lapse, the period starts on the day the claim was registered.
        var lapsed = SubscriptionPeriod.For(claim, Today.AddDays(-20), MonthBasis.Jalali, 1, Now);
        Assert.Equal(Today, lapsed.StartsOn);
        Assert.Equal(Jalali(1405, 10, 14), lapsed.EndsOn);
    }

    [Fact]
    public void Claims_are_checked_and_decided_once()
    {
        var off = SubscriptionPrice.Set(PeriodKind.Annual, 90_000, false, Today, 1).Value;
        var refused = SubscriptionClaim.Register(off, 24, 1, Today.AddDays(1), " ", null, 5, 2, Today, Now);
        Assert.Equal(
            ["kind:" + BillingErrors.PeriodNotOffered, "paidOn:" + TextRules.InvalidFormat, "reference:" + TextRules.Required],
            refused.Errors.Select(e => $"{e.Field}:{e.Code}").Order());

        var price = SubscriptionPrice.Set(PeriodKind.Monthly, 100_000, true, Today, 1).Value;
        var claim = SubscriptionClaim.Register(price, 24, 2_400_000, Today, "Ref-0002", "Paid by card.", 5, 2, Today, Now).Value;
        Assert.True(claim.RequestInformation().IsSuccess);
        Assert.Equal(ClaimState.NeedsInformation, claim.State);
        Assert.False(claim.Reject(1, Now, " ").IsSuccess);
        Assert.True(claim.Reject(1, Now, "The reference was not found.").IsSuccess);
        Assert.Equal(BillingErrors.ClaimNotOpen, Assert.Single(claim.Accept(1, Now).Errors).Code);
    }

    [Fact]
    public void Each_reminder_is_sent_once_and_a_missed_day_sends_one_not_several()
    {
        var subscription = Subscription.Create();
        var end = Today.AddDays(30);

        Assert.Null(subscription.DueReminder(end, end.AddDays(-15)));
        Assert.Equal(14, subscription.DueReminder(end, end.AddDays(-14)));
        subscription.MarkReminded(end, 14);
        Assert.Null(subscription.DueReminder(end, end.AddDays(-10)));

        // The check did not run between 7 and 2 days before the end: one reminder, the 7-day one.
        Assert.Equal(7, subscription.DueReminder(end, end.AddDays(-2)));
        subscription.MarkReminded(end, 7);
        Assert.Equal(1, subscription.DueReminder(end, end.AddDays(-1)));
        subscription.MarkReminded(end, 1);
        Assert.Null(subscription.DueReminder(end, end));
        Assert.Null(subscription.DueReminder(end, end.AddDays(1)));

        // A new end starts the reminders again.
        Assert.Equal(14, subscription.DueReminder(end.AddDays(90), end.AddDays(80)));
    }

    [Fact]
    public void The_month_basis_is_chosen_once_and_settings_are_bounded()
    {
        var settings = BillingSettings.Create();
        Assert.True(settings.ChooseMonthBasis(MonthBasis.Gregorian, Now).IsSuccess);
        Assert.Equal(BillingErrors.MonthBasisFixed, Assert.Single(settings.ChooseMonthBasis(MonthBasis.Jalali, Now).Errors).Code);
        Assert.Equal(MonthBasis.Gregorian, settings.MonthBasis);

        Assert.Equal(
            ["freeBelowApartments", "graceDays", "trialDays"],
            settings.Update(true, -1, 91, 0, null, null).Errors.Select(e => e.Field).Order());
        Assert.False(settings.SubscriptionRequired);
    }

    [Fact]
    public void The_deposit_account_needs_a_valid_iban_and_its_holder()
    {
        var settings = BillingSettings.Create();
        Assert.True(settings.Update(true, 30, 7, null, "ir22 0000-0000 0000 0000 0000 ۰۱", " Sample Operator ").IsSuccess);
        Assert.Equal("IR220000000000000000000001", settings.DepositIban);
        Assert.Equal("Sample Operator", settings.DepositAccountHolder);

        Assert.Equal("depositIban", Assert.Single(settings.Update(true, 30, 7, null, "IR230000000000000000000001", "Sample Operator").Errors).Field);
        Assert.Equal("depositIban", Assert.Single(settings.Update(true, 30, 7, null, "IR2200000000000000000001", "Sample Operator").Errors).Field);
        Assert.Equal("depositAccountHolder", Assert.Single(settings.Update(true, 30, 7, null, "IR030120000000000000000042", " ").Errors).Field);
        Assert.Equal("depositIban", Assert.Single(settings.Update(true, 30, 7, null, null, "Sample Operator").Errors).Field);
        Assert.Equal("IR220000000000000000000001", settings.DepositIban);

        Assert.True(settings.Update(true, 30, 7, null, "", "").IsSuccess);
        Assert.Null(settings.DepositIban);
        Assert.Null(settings.DepositAccountHolder);
    }

    private static BillingSettings Settings(int? freeBelow = null)
    {
        var settings = BillingSettings.Create();
        settings.Update(true, BillingSettings.DefaultTrialDays, BillingSettings.DefaultGraceDays, freeBelow, null, null);
        return settings;
    }

    private static DateOnly Jalali(int year, int month, int day) => SolarHijriCalendar.ToGregorian(SolarHijriDate.Create(year, month, day));
}
