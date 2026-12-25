using System.Net;
using BuildingHub.Contracts.Ledger;
using BuildingHub.Integration.Tests.Access;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Integration.Tests.Ledger;

/// <summary>What the ledger API tests share: days of the official table, a building whose books started on 1 Farvardin 1403
/// with the clock on 30 Azar 1405, and short forms of requests.</summary>
internal static class LedgerData
{
    public const string Root = "buildings/sample-tower/ledger";

    public static readonly DateOnly First1403 = new(2024, 3, 20);
    public static readonly DateOnly Bahman10Of1403 = new(2025, 1, 29);
    public static readonly DateOnly Last1403 = new(2025, 3, 20);
    public static readonly DateOnly First1404 = new(2025, 3, 21);
    public static readonly DateOnly Last1404 = new(2026, 3, 20);
    public static readonly DateOnly First1405 = new(2026, 3, 21);
    public static readonly DateOnly Today = new(2026, 12, 21);
    public static readonly DateOnly Last1405 = new(2027, 3, 20);
    public static readonly DateOnly First1406 = new(2027, 3, 21);

    /// <summary>Starts the building and its books, with the years from <paramref name="from"/> (1 Farvardin 1403) to 1405 open,
    /// and with a bank account unless <paramref name="bankAccount"/> is false.</summary>
    public static async Task<AppHost> StartAsync(DatabaseFixture database, bool bankAccount = true, DateOnly? from = null)
    {
        var host = await NotStartedAsync(database);
        await SetupData.StartBooksAsync(host, from ?? First1403);
        if (bankAccount)
        {
            await SetupData.AddBankAccountAsync(host, from ?? First1403);
        }

        return host;
    }

    /// <summary>The building as it was created: its books have not started, and it has no bank account.</summary>
    public static async Task<AppHost> NotStartedAsync(DatabaseFixture database)
    {
        var host = await AppHost.StartAsync(database);
        host.Clock.Advance(new DateTimeOffset(Today, new TimeOnly(8, 0), TimeSpan.Zero) - host.Clock.GetUtcNow());
        await SetupData.RunAsync(host);
        return host;
    }

    public static Task<ApiClient> ManagerAsync(AppHost host) => StaffAccounts.SignInAsync(host, "manager", SetupData.ManagerPassword);

    /// <summary>Posts an adjusting entry with a new key.</summary>
    public static Task<JournalEntryDetails> PostAsync(ApiClient manager, PostAdjustingEntryRequest entry) =>
        manager.PostOkAsync<JournalEntryDetails>(Root + "/entries", entry, Guid.NewGuid());

    /// <summary>An expense of <paramref name="rials"/> paid from the bank.</summary>
    public static PostAdjustingEntryRequest Expense(DateOnly date, long rials, string account = "5200", FundCode fund = FundCode.ResidentOperating, string reason = "Cleaning") =>
        new(date, reason, [new AdjustingLine(account, fund, rials, 0), new AdjustingLine("1100", fund, 0, rials)]);

    /// <summary>An income of <paramref name="rials"/> received in the bank.</summary>
    public static PostAdjustingEntryRequest Income(DateOnly date, long rials, string account = "4600", FundCode fund = FundCode.ResidentOperating) =>
        new(date, "Income", [new AdjustingLine("1100", fund, rials, 0), new AdjustingLine(account, fund, 0, rials)]);

    public static Task<FiscalYearClosingResponse> CloseAsync(AppHost host, ApiClient manager, long year) =>
        manager.PostOkAsync<FiscalYearClosingResponse>($"{Root}/fiscal-years/{year}/close", new CloseFiscalYearRequest(StaffAccounts.TotpCode(host, "manager")), Guid.NewGuid());

    public static async Task<long> YearIdAsync(ApiClient manager, string label) =>
        (await manager.GetOkAsync<FiscalYearsResponse>(Root + "/fiscal-years")).Items.Single(y => y.Label == label).Id!.Value;

    public static Task<bool> AuditedAsync(AppHost host, string action) =>
        host.WithDbAsync(db => db.AuditEvents.AnyAsync(e => e.Action == action && e.ActingRole == "Manager"));

    /// <summary>Checks that the answer is a 400 with these field errors, each <c>field: code</c>.</summary>
    public static async Task AssertFieldsAsync(HttpResponseMessage response, params string[] errors)
    {
        using (response)
        {
            var problem = await ApiClient.AssertProblemAsync(response, HttpStatusCode.BadRequest, "validation.invalid_request");
            Assert.Equal(errors, problem.GetProperty("errors").EnumerateArray().Select(e => $"{e.GetProperty("field").GetString()}: {e.GetProperty("code").GetString()}"));
        }
    }

    public static async Task AssertRefusedAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        using (response)
        {
            await ApiClient.AssertProblemAsync(response, status, code);
        }
    }
}
