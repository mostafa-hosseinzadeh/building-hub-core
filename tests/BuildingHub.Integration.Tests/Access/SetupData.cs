using BuildingHub.Application.Access;
using BuildingHub.Application.Tenancy;
using BuildingHub.Contracts.Building;
using BuildingHub.Domain.Ledger;
using BuildingHub.Domain.People;
using BuildingHub.Domain.Treasury;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingHub.Integration.Tests.Access;

/// <summary>The sample installation the tests start from: the administrator made by the installation wizard, and the
/// building "sample-tower" with its manager.</summary>
internal sealed record SampleSetup(long BuildingId, string Route, long AdministratorUserId, long ManagerUserId);

/// <summary>Synthetic setup data; no real people.</summary>
internal static class SetupData
{
    public const string AdminPassword = "admin-pass-7319-x";
    public const string ManagerPassword = "manager-pass-5521-y";

    /// <summary>The route of the sample building.</summary>
    public const string Route = "sample-tower";

    public static NewAccount Administrator => new("admin", "Sample Admin", "0912 000 0001", null, AdminPassword);

    public static NewAccount Manager => new("manager", "Sample Manager", "+98 912 000 0002", "manager@example.org", ManagerPassword);

    public static SetupRequest Request() => new(Administrator);

    public static BuildingSetup Building(string? route = Route, string name = "Sample Tower") =>
        new(route, name, "1 Sample Street", null, new DateOnly(2026, 3, 21), CurrencyUnit.Irt, DigitStyle.Western);

    /// <summary>Runs the installation wizard, then creates the sample building with its manager the way step T.3b's
    /// building creation will (the administrator is the manager when <paramref name="administratorIsManager"/>).</summary>
    public static async Task<SampleSetup> RunAsync(AppHost host, bool administratorIsManager = false)
    {
        ArgumentNullException.ThrowIfNull(host);
        using var client = host.CreateClient();
        var administrator = (await client.PostOkAsync<SetupResponse>("setup", Request())).AdministratorUserId;
        var manager = administratorIsManager ? administrator : await CreateAccountAsync(host, Manager);
        var buildingId = await CreateBuildingAsync(host, manager, Building());
        return new SampleSetup(buildingId, Route, administrator, manager);
    }

    /// <summary>Gives the sample building a bank account from <paramref name="from"/> on, the way the manager would, without
    /// the TOTP code. The account number is synthetic.</summary>
    public static Task<long> AddBankAccountAsync(AppHost host, DateOnly from)
    {
        ArgumentNullException.ThrowIfNull(host);
        return host.WithDbAsync(async db =>
        {
            var bank = await db.Banks.OrderBy(b => b.Id).FirstAsync();
            var account = MoneyAccount.OpenBank(
                MoneyAccount.Check(new BankAccountInput(bank.Id, "1002003001", null, null, ["Sample Holder"], null, null, 0, 0, 0), bank.MaxReserve).Value, from);
            db.MoneyAccounts.Add(account);
            await db.SaveChangesAsync();
            db.MoneyAccountNumbers.Add(MoneyAccountNumber.Of(account.Id, BankNumberKind.Account, "1002003001"));
            await db.SaveChangesAsync();
            return account.Id;
        });
    }

    /// <summary>Starts the books of the sample building on <paramref name="from"/> without any money or debts, and opens every
    /// fiscal year up to today's. OpeningBalancesTests start them the way the manager does.</summary>
    public static Task StartBooksAsync(AppHost host, DateOnly from)
    {
        ArgumentNullException.ThrowIfNull(host);
        return host.WithDbAsync(async db =>
        {
            var building = await db.Buildings.SingleAsync();
            Assert.Empty(building.ChangeSettings(building.Name, building.Address, building.TimeZone, from, building.DefaultCurrencyUnit, building.DefaultDigits));
            var year = await db.FiscalYears.SingleAsync();
            year.StartOn(from, building.FiscalYearStartMonth, building.FiscalYearStartDay);
            building.StartBooks();
            var today = building.DateOf(host.Clock.GetUtcNow());
            while (year.EndDate < today)
            {
                year = FiscalYear.OpenAfter(year.EndDate, building.FiscalYearStartMonth, building.FiscalYearStartDay);
                db.FiscalYears.Add(year);
            }

            return await db.SaveChangesAsync();
        });
    }

    /// <summary>Creates an account with a password and returns its id.</summary>
    public static async Task<long> CreateAccountAsync(AppHost host, NewAccount account)
    {
        ArgumentNullException.ThrowIfNull(host);
        await using var scope = host.Factory.Services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<IUserAccounts>().CreateAsync(account, CancellationToken.None)).Value;
    }

    /// <summary>Creates a building managed by <paramref name="managerUserId"/> and returns its id.</summary>
    public static async Task<long> CreateBuildingAsync(AppHost host, long managerUserId, BuildingSetup building)
    {
        ArgumentNullException.ThrowIfNull(host);
        await using var scope = host.Factory.Services.CreateAsyncScope();
        var created = await scope.ServiceProvider.GetRequiredService<CreateBuilding>().ExecuteAsync(managerUserId, building, CancellationToken.None);
        return created.IsSuccess ? created.Value : throw new InvalidOperationException("Building not created: " + created.Errors[0].Code);
    }
}
