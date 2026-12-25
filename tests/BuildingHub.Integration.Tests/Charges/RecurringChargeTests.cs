using System.Diagnostics;
using System.Globalization;
using System.Net;
using BuildingHub.Contracts.Charges;
using BuildingHub.Contracts.Rules;
using BuildingHub.Contracts.Treasury;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.Buildings;
using BuildingHub.Domain.People;
using BuildingHub.Integration.Tests.Access;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using static BuildingHub.Integration.Tests.Charges.ChargeData;
using static BuildingHub.Integration.Tests.Ledger.LedgerData;
using static BuildingHub.Integration.Tests.Treasury.TreasuryData;

namespace BuildingHub.Integration.Tests.Charges;

/// <summary>Recurring charges (R-0008 FR-10), who may do what with charges (R-0004), and a large preview (NFR-2). Runs on both
/// engines. Synthetic data only.</summary>
public sealed class RecurringChargeTests(DatabaseFixture database) : IAsyncLifetime
{
    private static readonly DateOnly FirstOfDey = new(2026, 12, 22);

    private readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private AppHost _host = null!;
    private ApiClient _manager = null!;

    public async ValueTask InitializeAsync()
    {
        _host = await StartAsync(database);
        _manager = await ManagerAsync(_host);
    }

    public async ValueTask DisposeAsync()
    {
        _manager.Dispose();
        await _host.DisposeAsync();
    }

    [Fact]
    public async Task A_period_is_issued_once_until_its_charge_is_reversed()
    {
        await HomeAsync(_manager, "1");
        var recurring = await AddAsync(1_000_000);
        Assert.Equal((FirstOfAzar, Today, null), (recurring.NextFrom, recurring.NextTo, recurring.LastIssued));

        // A refused issue leaves no draft behind.
        await AssertRefusedAsync(
            await _manager.PostAsync($"{Recurring}/{recurring.Id}/issue", new IssueRecurringChargeRequest(FirstOfAzar, Today, "", Today), idempotencyKey: Guid.NewGuid()), HttpStatusCode.Conflict, "charges.preview_outdated");
        Assert.Empty((await GetAsync(recurring.Id)).Drafts);

        var issued = await IssueMonthAsync(recurring.Id);

        Assert.Equal(("Monthly charge 1405/09", 1_000_000, recurring.Id), (issued.Charge.Name, issued.Charge.Total, issued.Charge.RecurringChargeId));
        recurring = Assert.Single(await _manager.GetOkAsync<IReadOnlyList<RecurringChargeItem>>(Recurring));
        Assert.Equal((new RecurringChargePeriod(issued.Charge.Id, FirstOfAzar, Today), FirstOfDey), (recurring.LastIssued, recurring.NextFrom));

        // Any day of the period counts, and a draft made before is checked when it is issued.
        var path = $"{Recurring}/{recurring.Id}";
        await AssertRefusedAsync(await _manager.GetAsync(Preview(recurring.Id, Today, FirstOfDey)), HttpStatusCode.Conflict, "charges.period_already_issued");
        await AssertRefusedAsync(await _manager.PostAsync(path + "/draft", new DraftRecurringChargeRequest(FirstOfAzar, Today)), HttpStatusCode.Conflict, "charges.period_already_issued");
        await AssertRefusedAsync(
            await _manager.PostAsync(path + "/issue", new IssueRecurringChargeRequest(FirstOfAzar, Today, "", Today), idempotencyKey: Guid.NewGuid()), HttpStatusCode.Conflict, "charges.period_already_issued");

        await _manager.PostOkAsync<ChargeDetails>($"{Batches}/{issued.Charge.Id}/reverse", new ReverseRecordRequest(Today, "Wrong amount"), Guid.NewGuid());
        var draft = await _manager.PostOkAsync<ChargeDetails>(path + "/draft", new DraftRecurringChargeRequest(FirstOfAzar, Today, "Azar and lift"));
        Assert.Equal(("Azar and lift", ChargeBatchState.Draft), (draft.Charge.Name, draft.Charge.State));
        Assert.Equal([draft.Charge.Id], (await GetAsync(recurring.Id)).Drafts.Select(d => d.ChargeId));
        var again = await IssueMonthAsync(recurring.Id);
        await AssertRefusedAsync(
            await _manager.PostAsync($"{Batches}/{draft.Charge.Id}/issue", new IssueChargeRequest((await PreviewAsync(_manager, draft.Charge.Id)).Fingerprint, Today), idempotencyKey: Guid.NewGuid()),
            HttpStatusCode.Conflict,
            "charges.period_already_issued");
        Assert.NotEqual(issued.Charge.Id, again.Charge.Id);
    }

    [Fact]
    public async Task Changes_are_for_later_periods_and_a_stopped_one_makes_no_charge()
    {
        await HomeAsync(_manager, "1");
        var recurring = await AddAsync(1_000_000);
        var issued = await IssueMonthAsync(recurring.Id);
        var path = $"{Recurring}/{recurring.Id}";

        await AssertFieldsAsync(await _manager.PostAsync(path + "/update", new SaveRecurringChargeRequest("", [])), "name: validation.required", "lines: validation.required");
        recurring = await _manager.PostOkAsync<RecurringChargeItem>(path + "/update", new SaveRecurringChargeRequest("Base charge", [await LineAsync(2_000_000)]));

        Assert.Equal(("Base charge", 2_000_000), (recurring.Name, Assert.Single(recurring.Lines).Amount));
        Assert.Equal((1_000_000, 1_000_000), (issued.Lines[0].Amount, (await _manager.GetOkAsync<ChargeDetails>($"{Batches}/{issued.Charge.Id}")).Lines[0].Amount));
        Assert.Equal(2_000_000, (await _manager.GetOkAsync<ChargePreview>(Preview(recurring.Id, FirstOfDey, FirstOfDey.AddDays(29)))).Totals.Total);

        Assert.False((await _manager.PostOkAsync<RecurringChargeItem>(path + "/stop", null)).IsActive);
        await AssertRefusedAsync(await _manager.GetAsync(Preview(recurring.Id, FirstOfDey, FirstOfDey)), HttpStatusCode.Conflict, "charges.recurring_stopped");
        Assert.True((await _manager.PostOkAsync<RecurringChargeItem>(path + "/resume", null)).IsActive);
        foreach (var action in new[] { "added", "changed", "stopped", "resumed" })
        {
            Assert.True(await AuditedAsync(_host, "charges.recurring_" + action), action);
        }
    }

    [Fact]
    public async Task The_manager_changes_the_auditor_and_the_administrator_read_and_others_see_nothing()
    {
        await HomeAsync(_manager, "1");
        var recurring = (await AddAsync(1_000_000)).Id;
        var draft = (await DraftAsync(_manager, await LineAsync(1_000_000))).Charge.Id;
        await StaffAccounts.CreateAsync(_host, "auditor", Role.Auditor);
        await StaffAccounts.CreateAsync(_host, "plainuser", null);
        using var auditor = await StaffAccounts.SignInAsync(_host, "auditor", StaffAccounts.Password);
        using var admin = await StaffAccounts.SignInAsync(_host, "admin", SetupData.AdminPassword);
        using var plain = await StaffAccounts.SignInAsync(_host, "plainuser", StaffAccounts.Password);
        using var anonymous = _host.CreateClient();

        foreach (var path in new[] { Batches, $"{Batches}/{draft}", $"{Batches}/{draft}/preview", Recurring, $"{Recurring}/{recurring}", Preview(recurring, FirstOfAzar, Today) })
        {
            foreach (var (client, status) in new[]
            {
                (_manager, HttpStatusCode.OK), (auditor, HttpStatusCode.OK), (admin, HttpStatusCode.OK), (plain, HttpStatusCode.NotFound), (anonymous, HttpStatusCode.Unauthorized),
            })
            {
                using var response = await client.GetAsync(path);
                Assert.True(status == response.StatusCode, $"{path}: {(int)response.StatusCode}");
            }
        }

        var reverse = new ReverseRecordRequest(Today, "Wrong");
        foreach (var (path, body) in new (string, object?)[]
        {
            (Batches, Azar()),
            ($"{Batches}/{draft}/update", Azar()),
            ($"{Batches}/{draft}/delete", null),
            ($"{Batches}/{draft}/issue", new IssueChargeRequest("", Today)),
            ($"{Batches}/{draft}/reverse", reverse),
            (Recurring, new SaveRecurringChargeRequest("Other", [])),
            ($"{Recurring}/{recurring}/update", new SaveRecurringChargeRequest("Other", [])),
            ($"{Recurring}/{recurring}/stop", null),
            ($"{Recurring}/{recurring}/resume", null),
            ($"{Recurring}/{recurring}/draft", new DraftRecurringChargeRequest(FirstOfAzar, Today)),
            ($"{Recurring}/{recurring}/issue", new IssueRecurringChargeRequest(FirstOfAzar, Today, "", Today)),
        })
        {
            await AssertRefusedAsync(await auditor.PostAsync(path, body, idempotencyKey: Guid.NewGuid()), HttpStatusCode.Forbidden, "access.forbidden_role");
            await AssertRefusedAsync(await admin.PostAsync(path, body, idempotencyKey: Guid.NewGuid()), HttpStatusCode.Forbidden, "tenancy.building_read_only");
            await AssertRefusedAsync(await plain.PostAsync(path, body, idempotencyKey: Guid.NewGuid()), HttpStatusCode.NotFound, "tenancy.building_not_found");
        }
    }

    [Fact]
    [Trait("NFR", "R-0008.NFR-2")]
    public async Task The_preview_of_200_apartments_and_10_lines_takes_under_a_second()
    {
        await SeedAsync(200);
        var water = await CategoryAsync(_manager, "Water");
        var methods = new[] { SplitMethod.Equal, SplitMethod.Area, SplitMethod.Residents, SplitMethod.Ratio, SplitMethod.Fixed };
        var draft = await DraftAsync(_manager, [.. Enumerable.Range(0, 10).Select(i => new SaveChargeLine(water, 10_000_019, Settings: Split(methods[i % 5], unit: 1_000, buffer: 2)))]);
        await PreviewAsync(_manager, draft.Charge.Id);

        var watch = Stopwatch.StartNew();
        var preview = await PreviewAsync(_manager, draft.Charge.Id);
        watch.Stop();

        TestContext.Current.SendDiagnosticMessage($"Preview of 200 apartments and 10 lines: {watch.ElapsedMilliseconds} ms");
        Assert.Equal((10, 200), (preview.Lines.Count, preview.Totals.PayerCount));
        Assert.All(preview.Lines, l => Assert.Equal(200, l.Shares.Count));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(1), $"{watch.Elapsed}");

        // The whole charge is one entry that balances, with a debt for each share and each buffer.
        var issued = await IssueAsync(_manager, draft.Charge.Id);
        Assert.Equal(preview.Totals.Total, issued.Charge.Total);
        Assert.Equal(4_000, await _host.WithDbAsync(db => db.Obligations.CountAsync(_token)));
    }

    private static string Preview(long recurring, DateOnly from, DateOnly to) =>
        string.Create(CultureInfo.InvariantCulture, $"{Recurring}/{recurring}/preview?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}");

    private async Task<SaveChargeLine> LineAsync(long amount) => new(await CategoryAsync(_manager, "Monthly charge"), amount, Settings: Split(SplitMethod.Fixed));

    private async Task<RecurringChargeItem> AddAsync(long amount) =>
        await _manager.PostOkAsync<RecurringChargeItem>(Recurring, new SaveRecurringChargeRequest("Monthly charge", [await LineAsync(amount)]));

    private Task<RecurringChargeItem> GetAsync(long id) => _manager.GetOkAsync<RecurringChargeItem>($"{Recurring}/{id}");

    private async Task<ChargeDetails> IssueMonthAsync(long id)
    {
        var preview = await _manager.GetOkAsync<ChargePreview>(Preview(id, FirstOfAzar, Today));
        return await _manager.PostOkAsync<ChargeDetails>($"{Recurring}/{id}/issue", new IssueRecurringChargeRequest(FirstOfAzar, Today, preview.Fingerprint, Today), Guid.NewGuid());
    }

    /// <summary>Apartments with a resident each, straight into the database.</summary>
    private Task<int> SeedAsync(int count) => _host.WithDbAsync(async db =>
    {
        var block = await db.Blocks.Select(b => b.Id).SingleAsync(_token);
        List<Apartment> apartments = [.. Enumerable.Range(1, count).Select(i => Apartment.Create(
            block, i.ToString(CultureInfo.InvariantCulture), 1, null, new ApartmentAttributes(60 + (i % 90), 1, 0, 1m), First1403).Value)];
        db.Apartments.AddRange(apartments);
        await db.SaveChangesAsync(_token);
        db.Tenures.AddRange(apartments.Select(a => Tenure.CreateResidency(a.Id, First1403, null, null).Value));
        db.Headcounts.AddRange(apartments.Select(a => Headcount.Create(a.Id, First1403, null, 1 + (int)(a.Id % 4)).Value));
        return await db.SaveChangesAsync(_token);
    });
}
