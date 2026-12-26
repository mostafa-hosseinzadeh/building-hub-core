using System.Net;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Ledger;
using BuildingHub.Domain.Access;
using BuildingHub.Integration.Tests.Access;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using static BuildingHub.Integration.Tests.Ledger.LedgerData;

namespace BuildingHub.Integration.Tests.Ledger;

/// <summary>Who reads and changes the ledger, per role, and what a past manager sees of it (R-0004 FR-3, FR-4).</summary>
public sealed class LedgerAccessTests(DatabaseFixture database) : IAsyncLifetime
{
    // The past manager's term ends on 1403/06/31.
    private static readonly DateOnly TermEnd = new(2024, 9, 21);
    private AppHost _host = null!;
    private long _inTerm;
    private long _afterTerm;
    private long _year;
    private long _account;

    public async ValueTask InitializeAsync()
    {
        _host = await StartAsync(database);
        await StaffAccounts.CreateAsync(_host, "auditor", Role.Auditor);
        await StaffAccounts.CreateAsync(_host, "plainuser", null);
        var past = await StaffAccounts.CreateAsync(_host, "pastmanager", null);
        await _host.WithDbAsync(db => db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "Access"."ManagementTerm" ("TenantId", "UserId", "StartedAt", "EndedAt", "CreatedAt")
            VALUES ((SELECT "Id" FROM "Tenancy"."Tenant"), {past}, {new DateTimeOffset(2023, 3, 21, 8, 0, 0, TimeSpan.Zero)}, {new DateTimeOffset(2024, 9, 21, 12, 0, 0, TimeSpan.Zero)}, {DateTimeOffset.UtcNow})
            """));
        await _host.WithDbAsync(async db =>
        {
            await StaffAccounts.ActivateAsync(db, past);
            return 0;
        });

        using var manager = await ManagerAsync(_host);
        _inTerm = (await PostAsync(manager, Expense(TermEnd, 100))).Id;
        _afterTerm = (await manager.PostOkAsync<JournalEntryDetails>($"{Root}/entries/{_inTerm}/reverse", new ReverseEntryRequest(TermEnd.AddDays(1), "Wrong"), Guid.NewGuid())).Id;
        _year = await YearIdAsync(manager, "1403");
        _account = (await manager.PostOkAsync<AccountItem>(Root + "/accounts", new AddAccountRequest(Contracts.Ledger.AccountType.Asset, "1900", "سایر", "Other"))).Id;
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task Only_the_manager_changes_the_ledger()
    {
        using var admin = await StaffAccounts.SignInAsync(_host, "admin", SetupData.AdminPassword);
        using var auditor = await StaffAccounts.SignInAsync(_host, "auditor", StaffAccounts.Password);
        using var past = await StaffAccounts.SignInAsync(_host, "pastmanager", StaffAccounts.Password);
        using var plain = await StaffAccounts.SignInAsync(_host, "plainuser", StaffAccounts.Password);
        using var anonymous = _host.CreateClient();
        using var manager = await ManagerAsync(_host);
        var entry = (await PostAsync(manager, Expense(Today, 100))).Id;
        foreach (var (path, body) in new (string, object?)[]
        {
            ("accounts", new AddAccountRequest(Contracts.Ledger.AccountType.Asset, "1910", "سایر", "Other")),
            ($"accounts/{_account}/rename", new RenameAccountRequest("سایر", "Others")),
            ($"accounts/{_account}/deactivate", null),
            ($"accounts/{_account}/activate", null),
            ("entries", Expense(Today, 100)),
            ($"entries/{entry}/reverse", new ReverseEntryRequest(Today, "Wrong")),
            ($"fiscal-years/{_year}/close", new CloseFiscalYearRequest(StaffAccounts.TotpCode(_host, "manager"))),
            ($"fiscal-years/{_year}/reopen", new ReopenFiscalYearRequest("Reason", StaffAccounts.TotpCode(_host, "manager"))),
            ("fiscal-years/start", new ChangeFiscalYearStartRequest(7, 1)),
            ("fiscal-years/start/cancel", null),
        })
        {
            await Check(auditor, HttpStatusCode.Forbidden, "access.forbidden_role");
            await Check(past, HttpStatusCode.Forbidden, "access.forbidden_role");
            await Check(admin, HttpStatusCode.Forbidden, "tenancy.building_read_only");
            await Check(plain, HttpStatusCode.NotFound, "tenancy.building_not_found");
            await Check(anonymous, HttpStatusCode.Unauthorized, "access.unauthenticated");
            using var allowed = await manager.PostAsync($"{Root}/{path}", body, idempotencyKey: Guid.NewGuid());
            Assert.True(allowed.IsSuccessStatusCode, $"{path}: {(int)allowed.StatusCode} {await allowed.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)}");

            async Task Check(ApiClient client, HttpStatusCode status, string code) =>
                await AssertRefusedAsync(await client.PostAsync($"{Root}/{path}", body, idempotencyKey: Guid.NewGuid()), status, code);
        }
    }

    [Fact]
    public async Task The_manager_the_auditor_and_the_administrator_read_the_ledger()
    {
        var balance = $"trial-balance?from={First1403:yyyy-MM-dd}&to={Last1403:yyyy-MM-dd}";
        foreach (var (login, password, reads) in new[]
        {
            ("manager", SetupData.ManagerPassword, true),
            ("auditor", StaffAccounts.Password, true),
            ("admin", SetupData.AdminPassword, true),
            ("plainuser", StaffAccounts.Password, false),
        })
        {
            using var client = await StaffAccounts.SignInAsync(_host, login, password);
            foreach (var path in new[] { "accounts", "fiscal-years", "entries", $"entries/{_inTerm}", balance })
            {
                using var response = await client.GetAsync($"{Root}/{path}");
                Assert.True((reads ? HttpStatusCode.OK : HttpStatusCode.NotFound) == response.StatusCode, $"{login} {path}: {(int)response.StatusCode}");
            }
        }

        using var anonymous = _host.CreateClient();
        await AssertRefusedAsync(await anonymous.GetAsync(Root + "/entries"), HttpStatusCode.Unauthorized, "access.unauthenticated");
    }

    [Fact]
    [Trait("AC", "R-0004.AC-2")]
    public async Task A_past_manager_reads_the_entries_of_their_term_only()
    {
        using var past = await StaffAccounts.SignInAsync(_host, "pastmanager", StaffAccounts.Password);

        // The reversal is dated after the term, so nothing tells of it.
        var entry = Assert.Single((await past.GetOkAsync<PagedList<JournalEntryItem>>(Root + "/entries")).Items);
        Assert.Equal((_inTerm, false), (entry.Id, entry.IsReversed));
        Assert.Null((await past.GetOkAsync<JournalEntryDetails>($"{Root}/entries/{_inTerm}")).ReversedBy);
        await AssertRefusedAsync(await past.GetAsync($"{Root}/entries/{_afterTerm}"), HttpStatusCode.NotFound, "http.not_found");
        Assert.All((await past.GetOkAsync<AccountsResponse>(Root + "/accounts")).Items, a => Assert.Null(a.Balance));
        await past.GetOkAsync<FiscalYearsResponse>(Root + "/fiscal-years");
        await AssertRefusedAsync(await past.GetAsync($"{Root}/trial-balance?from=2024-03-20&to=2024-09-21"), HttpStatusCode.Forbidden, "access.forbidden_role");
    }

    [Fact]
    [Trait("AC", "R-0004.AC-2")]
    public async Task A_past_manager_with_two_terms_reads_both_and_not_the_time_between()
    {
        // The second term is from 1403/08/01 to 1403/09/30.
        DateOnly secondStart = new(2024, 10, 22), secondEnd = new(2024, 12, 20);
        await _host.WithDbAsync(db => db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "Access"."ManagementTerm" ("TenantId", "UserId", "StartedAt", "EndedAt", "CreatedAt")
            SELECT "TenantId", "UserId", {new DateTimeOffset(2024, 10, 22, 8, 0, 0, TimeSpan.Zero)}, {new DateTimeOffset(2024, 12, 20, 12, 0, 0, TimeSpan.Zero)}, {DateTimeOffset.UtcNow}
            FROM "Access"."ManagementTerm" WHERE "EndedAt" IS NOT NULL
            """));
        using var manager = await ManagerAsync(_host);
        var between = (await PostAsync(manager, Expense(secondStart.AddDays(-1), 100))).Id;
        var second = new[] { (await PostAsync(manager, Expense(secondStart, 100))).Id, (await PostAsync(manager, Expense(secondEnd, 100))).Id };
        var after = (await PostAsync(manager, Expense(secondEnd.AddDays(1), 100))).Id;

        using var past = await StaffAccounts.SignInAsync(_host, "pastmanager", StaffAccounts.Password);

        Assert.Equal([_inTerm, .. second], (await past.GetOkAsync<PagedList<JournalEntryItem>>(Root + "/entries")).Items.Select(e => e.Id).Order());
        foreach (var hidden in new[] { _afterTerm, between, after })
        {
            await AssertRefusedAsync(await past.GetAsync($"{Root}/entries/{hidden}"), HttpStatusCode.NotFound, "http.not_found");
        }
    }
}
