using System.Net;
using BuildingHub.Application.Access;
using BuildingHub.Application.Billing;
using BuildingHub.Application.Common;
using BuildingHub.Application.Tenancy;
using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Billing;
using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.People;
using BuildingHub.Contracts.Support;
using BuildingHub.Domain.Billing;
using BuildingHub.Integration.Tests.Access;
using BuildingHub.Integration.Tests.Infrastructure;
using BuildingHub.Integration.Tests.People;
using BuildingHub.Integration.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ClaimState = BuildingHub.Contracts.Billing.ClaimState;
using MonthBasis = BuildingHub.Contracts.Billing.MonthBasis;
using PeriodKind = BuildingHub.Contracts.Billing.PeriodKind;
using SubscriptionState = BuildingHub.Contracts.Billing.SubscriptionState;

namespace BuildingHub.Integration.Tests.Billing;

/// <summary>Building subscriptions (R-0026): prices and the free limit, claims with their tickets and the
/// administrator's decisions, the read-only building when unpaid, reminders, receipts, and the month basis chosen at
/// setup. Runs on both engines. Synthetic data only.</summary>
public sealed class SubscriptionTests(DatabaseFixture database) : IAsyncLifetime
{
    private const string Building = "buildings/sample-tower";

    private readonly RecordingEmailNotices _emails = new();
    private AppHost _host = null!;
    private SampleSetup _setup = null!;
    private ApiClient _admin = null!;
    private ApiClient _manager = null!;

    private DateOnly Today => UserRoles.PlatformDate(_host.Clock.GetUtcNow());

    public async ValueTask InitializeAsync()
    {
        _host = await AppHost.StartAsync(database, services: s => s.AddSingleton<IEmailNotices>(_emails));
        _setup = await SetupData.RunAsync(_host);
        _admin = await StaffAccounts.SignInAsync(_host, "admin", SetupData.AdminPassword);
        _manager = await StaffAccounts.SignInAsync(_host, "manager", SetupData.ManagerPassword);
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        _manager.Dispose();
        await _host.DisposeAsync();
    }

    [Fact]
    [Trait("AC", "R-0026.AC-2b")]
    [Trait("AC", "R-0026.AC-3")]
    [Trait("AC", "R-0026.AC-4")]
    public async Task A_claim_is_priced_per_apartment_and_its_accepted_period_starts_after_the_current_one()
    {
        // The rows a new building starts with: its chart, funds and first fiscal year.
        var ledgerRows = await LedgerRowsAsync();
        await _admin.PostOkAsync<BillingSettingsResponse>("platform/billing/settings", new UpdateBillingSettingsRequest(true, 30, 7, 10, null, null));
        var settings = await _admin.PostOkAsync<BillingSettingsResponse>("platform/billing/prices", new SetSubscriptionPriceRequest(PeriodKind.Quarterly, 100_000, true));
        Assert.Empty(settings.Prices);
        Assert.Equal(new SubscriptionPriceItem(PeriodKind.Quarterly, 100_000, true, Today.AddDays(1)), Assert.Single(settings.UpcomingPrices));

        // As for a building created below the free limit, the trial has not started.
        await _host.WithDbAsync(db => db.Database.ExecuteSqlInterpolatedAsync(
            $"""UPDATE "Billing"."Subscription" SET "TrialStartedOn" = NULL, "TrialEndsOn" = NULL WHERE "TenantId" = {_setup.BuildingId}"""));

        // AC-2b: below the free limit of 10 apartments, no subscription is needed.
        await ApartmentsAsync(1, 9);
        var free = await _manager.GetOkAsync<SubscriptionResponse>($"{Building}/billing/subscription");
        Assert.Equal((SubscriptionState.Free, 9), (free.Status.State, free.ActiveApartments));

        // Reaching the limit starts the trial.
        await ApartmentsAsync(10, 24);
        var trial = await _manager.GetOkAsync<SubscriptionResponse>($"{Building}/billing/subscription");
        Assert.Equal((SubscriptionState.Trial, Today.AddDays(29)), (trial.Status.State, trial.Status.TrialEndsOn));
        Assert.Equal(MonthBasis.Jalali, trial.MonthBasis);
        var offer = Assert.Single(trial.Offers);
        Assert.Equal((PeriodKind.Quarterly, 7_200_000L, Today.AddDays(30)), (offer.Kind, offer.Fee, offer.StartsOn));

        // AC-3: ten days of the trial remain when the claim is accepted.
        await _admin.PostOkAsync<BuildingSubscriptionResponse>($"platform/billing/buildings/{_setup.BuildingId}/trial", new SetTrialEndRequest(Today.AddDays(9)));
        var claim = await _manager.PostOkAsync<SubscriptionClaimItem>($"{Building}/billing/claims", new RegisterSubscriptionClaimRequest(PeriodKind.Quarterly, 7_200_000, Today, "Ref-0001", "Paid from the building's account."));
        Assert.Equal((24, 100_000L, 7_200_000L, ClaimState.Submitted), (claim.ApartmentCount, claim.PricePerApartmentMonth, claim.Fee, claim.State));
        using (var second = await _manager.PostAsync($"{Building}/billing/claims", new RegisterSubscriptionClaimRequest(PeriodKind.Quarterly, 7_200_000, Today, "Ref-0002", null)))
        {
            await ApiClient.AssertProblemAsync(second, HttpStatusCode.Conflict, "billing.claim_already_open");
        }

        // The claim opened a subscription ticket that carries it.
        var ticket = await _admin.GetOkAsync<TicketDetails>($"platform/tickets/{claim.TicketId}");
        Assert.Equal(TicketCategory.Subscription, ticket.Ticket.Category);
        Assert.Equal(claim.Id, ticket.SubscriptionClaim!.Id);
        Assert.Contains("7,200,000", Assert.Single(ticket.Messages).Body, StringComparison.Ordinal);

        var asked = await _admin.PostOkAsync<SubscriptionClaimItem>($"platform/billing/claims/{claim.Id}/request-information", new SubscriptionClaimDecisionRequest("Please send the bank's tracking number."));
        Assert.Equal(ClaimState.NeedsInformation, asked.State);
        Assert.Equal(TicketState.WaitingForManager, (await _manager.GetOkAsync<TicketDetails>($"{Building}/support/tickets/{claim.TicketId}")).Ticket.State);

        var accepted = await _admin.PostOkAsync<SubscriptionClaimItem>($"platform/billing/claims/{claim.Id}/accept", new SubscriptionClaimDecisionRequest(null));
        Assert.Equal(ClaimState.Accepted, accepted.State);
        var page = await _manager.GetOkAsync<SubscriptionResponse>($"{Building}/billing/subscription");
        var period = Assert.Single(page.Periods);
        Assert.Equal(accepted.PeriodId, period.Id);
        Assert.Equal(Today.AddDays(10), period.StartsOn);
        Assert.Equal(BillingCalendar.LastDay(Domain.Billing.MonthBasis.Jalali, Today.AddDays(10), 3), period.EndsOn);
        Assert.Equal((SubscriptionState.Trial, period.EndsOn), (page.Status.State, page.Status.CoveredThrough));
        Assert.Equal(TicketState.Resolved, (await _manager.GetOkAsync<TicketDetails>($"{Building}/support/tickets/{claim.TicketId}")).Ticket.State);
        Assert.Contains(_emails.Sent, e => e.UserId == _setup.ManagerUserId && e.Body.Contains($"ticket {claim.TicketId}) was accepted", StringComparison.Ordinal));

        // The receipt is a PDF for the manager.
        using (var receipt = await _manager.GetAsync($"{Building}/billing/periods/{period.Id}/receipt?language=en"))
        {
            Assert.Equal(HttpStatusCode.OK, receipt.StatusCode);
            Assert.Equal("application/pdf", receipt.Content.Headers.ContentType!.MediaType);
            Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(await receipt.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken))[..4], StringComparison.Ordinal);
        }

        using (var decidedAgain = await _admin.PostAsync($"platform/billing/claims/{claim.Id}/reject", new SubscriptionClaimDecisionRequest("Too late.")))
        {
            await ApiClient.AssertProblemAsync(decidedAgain, HttpStatusCode.Conflict, "billing.claim_not_open");
        }

        // Each step is audited in the building's chain.
        var audit = await _host.WithDbAsync(db => db.AuditEvents.IgnoreQueryFilters()
            .Where(e => e.TenantId == _setup.BuildingId && e.Action.StartsWith("billing."))
            .OrderBy(e => e.Id).Select(e => e.Action).ToListAsync());
        Assert.Equal(["billing.trial_started", "billing.trial_set", "billing.claim_registered", "billing.claim_information_requested", "billing.claim_accepted"], audit);

        // AC-4: no subscription action writes to the building's ledger.
        Assert.Equal(ledgerRows, await LedgerRowsAsync());
        Assert.Equal(0, await _host.WithDbAsync(db => db.JournalEntries.CountAsync()));
    }

    [Fact]
    public async Task The_operators_deposit_account_is_shown_to_managers()
    {
        using (var invalid = await _admin.PostAsync("platform/billing/settings", new UpdateBillingSettingsRequest(true, 30, 7, null, "IR230000000000000000000001", "Sample Operator")))
        {
            Assert.Contains("depositIban", (await ApiClient.AssertProblemAsync(invalid, HttpStatusCode.BadRequest, "validation.invalid_request")).GetRawText(), StringComparison.Ordinal);
        }

        var settings = await _admin.PostOkAsync<BillingSettingsResponse>(
            "platform/billing/settings", new UpdateBillingSettingsRequest(true, 30, 7, null, "IR22 0000 0000 0000 0000 0000 01", "Sample Operator"));
        var expected = new DepositAccountItem("IR220000000000000000000001", "Sample Operator");
        Assert.Equal(expected, settings.DepositAccount);
        Assert.Equal(expected, (await _manager.GetOkAsync<SubscriptionResponse>($"{Building}/billing/subscription")).DepositAccount);

        await _admin.PostOkAsync<BillingSettingsResponse>("platform/billing/settings", new UpdateBillingSettingsRequest(true, 30, 7, null, null, null));
        Assert.Null((await _manager.GetOkAsync<SubscriptionResponse>($"{Building}/billing/subscription")).DepositAccount);
    }

    [Fact]
    public async Task A_rejected_claim_needs_a_reason_and_a_new_claim_may_follow()
    {
        await _admin.PostOkAsync<BillingSettingsResponse>("platform/billing/settings", new UpdateBillingSettingsRequest(true, 30, 7, null, null, null));
        using (var notOffered = await _manager.PostAsync($"{Building}/billing/claims", new RegisterSubscriptionClaimRequest(PeriodKind.Monthly, 100_000, Today, "Ref-0003", null)))
        {
            await ApiClient.AssertProblemAsync(notOffered, HttpStatusCode.Conflict, "billing.period_not_offered");
        }

        await _admin.PostOkAsync<BillingSettingsResponse>("platform/billing/prices", new SetSubscriptionPriceRequest(PeriodKind.Monthly, 150_000, true));
        using (var invalid = await _manager.PostAsync($"{Building}/billing/claims", new RegisterSubscriptionClaimRequest(PeriodKind.Monthly, 0, Today.AddDays(1), "", null)))
        {
            var problem = (await ApiClient.AssertProblemAsync(invalid, HttpStatusCode.BadRequest, "validation.invalid_request")).GetRawText();
            Assert.Contains("amount", problem, StringComparison.Ordinal);
            Assert.Contains("paidOn", problem, StringComparison.Ordinal);
            Assert.Contains("reference", problem, StringComparison.Ordinal);
        }

        var claim = await _manager.PostOkAsync<SubscriptionClaimItem>($"{Building}/billing/claims", new RegisterSubscriptionClaimRequest(PeriodKind.Monthly, 100_000, Today, "Ref-0004", null));
        Assert.Equal(0, claim.Fee);
        using (var bare = await _admin.PostAsync($"platform/billing/claims/{claim.Id}/reject", new SubscriptionClaimDecisionRequest(null)))
        {
            Assert.Contains("reason", (await ApiClient.AssertProblemAsync(bare, HttpStatusCode.BadRequest, "validation.invalid_request")).GetRawText(), StringComparison.Ordinal);
        }

        var rejected = await _admin.PostOkAsync<SubscriptionClaimItem>($"platform/billing/claims/{claim.Id}/reject", new SubscriptionClaimDecisionRequest("No payment with this reference."));
        Assert.Equal((ClaimState.Rejected, "No payment with this reference."), (rejected.State, rejected.Reason));
        var open = await _admin.GetOkAsync<Contracts.Common.PagedList<SubscriptionClaimItem>>("platform/billing/claims?state=open");
        Assert.Empty(open.Items);
        var all = await _admin.GetOkAsync<Contracts.Common.PagedList<SubscriptionClaimItem>>($"platform/billing/claims?buildingId={_setup.BuildingId}");
        Assert.Equal((SetupData.Route, "Sample Tower"), (all.Items[0].BuildingRoute, all.Items[0].BuildingName));

        var next = await _manager.PostOkAsync<SubscriptionClaimItem>($"{Building}/billing/claims", new RegisterSubscriptionClaimRequest(PeriodKind.Monthly, 150_000, Today, "Ref-0005", null));
        Assert.Equal(ClaimState.Submitted, next.State);
    }

    [Fact]
    [Trait("AC", "R-0026.AC-1")]
    [Trait("AC", "R-0026.AC-2")]
    public async Task An_unpaid_building_is_read_only_but_for_claims_and_tickets_and_its_members_see_why()
    {
        await _admin.PostOkAsync<BillingSettingsResponse>("platform/billing/settings", new UpdateBillingSettingsRequest(true, 30, 7, null, null, null));
        await _admin.PostOkAsync<BillingSettingsResponse>("platform/billing/prices", new SetSubscriptionPriceRequest(PeriodKind.Monthly, 100_000, true));
        await NextDayAsync();
        var apartment = await PeopleData.ApartmentAsync(_host, "5");
        var resident = await ResidentAsync(apartment);

        // In grace, only the manager sees the banner.
        await EndTrialAsync(daysAgo: 3);
        Assert.Equal(SubscriptionState.Grace, (await SessionAsync(_manager)).Subscription!.State);
        Assert.Null((await SessionAsync(resident)).Subscription);

        // AC-1: the trial ended 8 days ago with the default 7 days of grace; the resident still reads, with the banner.
        await EndTrialAsync(daysAgo: 8);
        Assert.Equal(new SubscriptionNotice(SubscriptionState.Unpaid, Today.AddDays(-8), null), (await SessionAsync(resident)).Subscription);
        Assert.NotEmpty((await resident.GetOkAsync<Contracts.Common.PagedList<TenureSummary>>($"{Building}/people/tenures")).Items);

        // AC-2: a write answers 402; a subscription claim and a ticket go through.
        using (var write = await _manager.PostAsync($"{Building}/apartments", new CreateApartmentRequest("6", 1, null, 80, 1, 1, 1m, PeopleData.Farvardin1403)))
        {
            await ApiClient.AssertProblemAsync(write, HttpStatusCode.PaymentRequired, "billing.subscription_inactive");
        }

        await _manager.PostOkAsync<SubscriptionClaimItem>($"{Building}/billing/claims", new RegisterSubscriptionClaimRequest(PeriodKind.Monthly, 100_000, Today, "Ref-0006", null));
        await _manager.PostOkAsync<TicketDetails>($"{Building}/support/tickets", new OpenTicketRequest(TicketCategory.Bug, "Banner", "The banner shows.", null, null));
        Assert.Equal(SubscriptionState.Unpaid, (await SessionAsync(_manager)).Subscription!.State);

        // Writing returns as soon as the administrator frees the building, or accepts a period.
        await _admin.PostOkAsync<BuildingSubscriptionResponse>($"platform/billing/buildings/{_setup.BuildingId}/requirement", new SetSubscriptionRequirementRequest(false));
        await _manager.PostOkAsync<ApartmentDetails>($"{Building}/apartments", new CreateApartmentRequest("6", 1, null, 80, 1, 1, 1m, PeopleData.Farvardin1403));
        Assert.Null((await SessionAsync(_manager)).Subscription);
        resident.Dispose();
    }

    [Fact]
    [Trait("AC", "R-0026.FR-6")]
    public async Task Managers_are_reminded_14_7_and_1_days_before_the_end_once_each()
    {
        await _admin.PostOkAsync<BillingSettingsResponse>("platform/billing/settings", new UpdateBillingSettingsRequest(true, 30, 7, null, null, null));
        await _admin.PostOkAsync<BuildingSubscriptionResponse>($"platform/billing/buildings/{_setup.BuildingId}/trial", new SetTrialEndRequest(Today.AddDays(14)));

        Assert.Equal(1, await RemindAsync());
        Assert.Equal(0, await RemindAsync());
        _host.Clock.Advance(TimeSpan.FromDays(7));
        Assert.Equal(1, await RemindAsync());
        _host.Clock.Advance(TimeSpan.FromDays(6));
        Assert.Equal(1, await RemindAsync());
        _host.Clock.Advance(TimeSpan.FromDays(1));
        Assert.Equal(0, await RemindAsync());

        var reminders = _emails.Sent.Where(e => e.UserId == _setup.ManagerUserId && e.Subject == "BuildingHub: subscription").Select(e => e.Body).ToList();
        Assert.Equal(3, reminders.Count);
        Assert.StartsWith("The building's subscription ends in 14 days", reminders[0], StringComparison.Ordinal);
        Assert.StartsWith("The building's subscription ends in 1 days", reminders[2], StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_month_basis_is_chosen_at_setup_and_fixed_from_then_on()
    {
        await using var host = await AppHost.StartAsync(database);
        using (var client = host.CreateClient())
        {
            await client.PostOkAsync<SetupResponse>("setup", new SetupRequest(SetupData.Administrator, MonthBasis.Gregorian));
        }

        using var admin = await StaffAccounts.SignInAsync(host, "admin", SetupData.AdminPassword);
        var settings = await admin.GetOkAsync<BillingSettingsResponse>("platform/billing/settings");
        Assert.Equal((MonthBasis.Gregorian, false, 30, 7, (int?)null), (settings.MonthBasis, settings.SubscriptionRequired, settings.TrialDays, settings.GraceDays, settings.FreeBelowApartments));

        await using var scope = host.Factory.Services.CreateAsyncScope();
        var installation = scope.ServiceProvider.GetRequiredService<Installation>();
        var changed = await installation.CreateAdministratorAsync(
            new NewAccount(null, "Second Admin", "0912 000 0098", null, "second-admin-pass-4411"), AdministratorSource.Command, Domain.Billing.MonthBasis.Jalali, TestContext.Current.CancellationToken);
        Assert.Equal("billing.month_basis_fixed", Assert.Single(changed.Errors).Code);
    }

    /// <summary>Moves to the next day, when prices set today apply; sessions do not last that long, so the
    /// administrator and the manager sign in again.</summary>
    private async Task NextDayAsync()
    {
        _host.Clock.Advance(TimeSpan.FromDays(1));
        _admin.Dispose();
        _manager.Dispose();
        _admin = await StaffAccounts.SignInAsync(_host, "admin", SetupData.AdminPassword);
        _manager = await StaffAccounts.SignInAsync(_host, "manager", SetupData.ManagerPassword);
    }

    private async Task ApartmentsAsync(int from, int to)
    {
        for (var number = from; number <= to; number++)
        {
            await _manager.PostOkAsync<ApartmentDetails>($"{Building}/apartments", new CreateApartmentRequest(number.ToString(System.Globalization.CultureInfo.InvariantCulture), 1, null, 80, 1, 1, 1m, PeopleData.Farvardin1403));
        }
    }

    /// <summary>A resident of <paramref name="apartmentId"/> with an account, signed in.</summary>
    private async Task<ApiClient> ResidentAsync(long apartmentId)
    {
        var phone = StaffAccounts.NextPhone();
        var userId = await SetupData.CreateAccountAsync(_host, new NewAccount("resident", "Sample Resident", phone, null, StaffAccounts.Password));
        var party = await _host.WithDbAsync(db => StaffAccounts.MemberAsync(db, userId, phone, "Sample", "Resident", _host.Clock.GetUtcNow()));
        await _manager.PostOkAsync<CreateTenureResponse>($"{Building}/people/tenures", PeopleData.Residency(apartmentId, PeopleData.Farvardin1403, null, party.Id));
        return await StaffAccounts.SignInAsync(_host, "resident", StaffAccounts.Password);
    }

    /// <summary>Moves the building's trial so that it ended <paramref name="daysAgo"/> days ago.</summary>
    private Task<int> EndTrialAsync(int daysAgo)
    {
        var end = Today.AddDays(-daysAgo);
        var start = end.AddDays(-29);
        return _host.WithDbAsync(db => db.Database.ExecuteSqlInterpolatedAsync(
            $"""UPDATE "Billing"."Subscription" SET "TrialStartedOn" = {start}, "TrialEndsOn" = {end} WHERE "TenantId" = {_setup.BuildingId}"""));
    }

    private static async Task<BuildingSessionResponse> SessionAsync(ApiClient client) =>
        await client.GetOkAsync<BuildingSessionResponse>($"{Building}/access/session");

    private async Task<int> RemindAsync()
    {
        await using var scope = _host.Factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<SubscriptionReminders>().RunAsync(CancellationToken.None);
    }

    /// <summary>The rows in every table of the <c>Ledger</c> schema (none exist before milestone M2).</summary>
    private Task<int> LedgerRowsAsync() => _host.WithDbAsync(async db =>
    {
        var tables = await db.Database.SqlQuery<string>($"SELECT table_name AS \"Value\" FROM information_schema.tables WHERE table_schema = 'Ledger'").ToListAsync();
        var rows = 0;
        foreach (var table in tables)
        {
#pragma warning disable EF1002 // The table names come from the database's own catalogue.
            rows += await db.Database.SqlQueryRaw<int>($"SELECT COUNT(*) AS \"Value\" FROM \"Ledger\".\"{table}\"").SingleAsync();
#pragma warning restore EF1002
        }

        return rows;
    });
}
