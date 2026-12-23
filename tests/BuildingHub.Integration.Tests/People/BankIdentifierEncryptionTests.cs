using BuildingHub.Contracts.Charges;
using BuildingHub.Contracts.Ledger;
using BuildingHub.Contracts.People;
using BuildingHub.Contracts.System;
using BuildingHub.Contracts.Treasury;
using BuildingHub.Domain.Treasury;
using BuildingHub.Infrastructure.Security;
using BuildingHub.Integration.Tests.Access;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using DomainDetail = BuildingHub.Domain.People.PaymentDetail;
using DomainKind = BuildingHub.Domain.People.BankNumberKind;

namespace BuildingHub.Integration.Tests.People;

/// <summary>Bank numbers encrypted at rest and the job that converts them after the setting changes (R-0020 NFR-2, R-0027
/// NFR-1). Synthetic numbers.</summary>
public sealed class BankIdentifierEncryptionTests(DatabaseFixture database) : IDisposable
{
    private const string Providers = "buildings/sample-tower/people/providers";
    private const string Expenses = "buildings/sample-tower/treasury/expenses";
    private const string Number = "IR590990000000000100200301";

    private readonly string _keys = Directory.CreateTempSubdirectory("buildinghub-keys-").FullName;

    public void Dispose() => Directory.Delete(_keys, recursive: true);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Numbers_stored_the_other_way_are_found_and_converted(bool encrypts)
    {
        await using var host = await AppHost.StartAsync(database, Settings(encrypts));
        await SetupData.RunAsync(host);
        using var manager = await StaffAccounts.SignInAsync(host, "manager", SetupData.ManagerPassword);
        var category = (await manager.GetOkAsync<IReadOnlyList<ServiceCategoryItem>>("service-categories"))[0].Id;
        var old = await ProviderAsync("Sample Cleaner");
        var provider = await ProviderAsync("Sample Gardener");

        // A number kept from before the setting changed.
        var before = new BankNumberProtector(new ConfigurationBuilder().AddInMemoryCollection(Settings(!encrypts)).Build(), NullLogger<BankNumberProtector>.Instance);
        await host.WithDbAsync(db =>
        {
            var detail = DomainDetail.ForParty(old, DomainDetail.Check(DomainKind.Iban, Number, null, "Sample Holder").Value, before.Protect(Number));
            detail.SetDefault(true);
            db.PaymentDetails.Add(detail);
            return db.SaveChangesAsync();
        });

        // The building's own account and what an expense was paid to are converted too.
        await host.WithDbAsync(async db =>
        {
            var bank = await db.Banks.OrderBy(b => b.Id).FirstAsync();
            var account = MoneyAccount.OpenBank(
                MoneyAccount.Check(new BankAccountInput(bank.Id, "1002003001", null, null, ["Sample Holder"], null, null, 0, 0, 0), bank.MaxReserve).Value, new DateOnly(2026, 3, 21));
            db.MoneyAccounts.Add(account);
            await db.SaveChangesAsync();
            db.MoneyAccountNumbers.Add(MoneyAccountNumber.Of(account.Id, DomainKind.Account, before.Protect("1002003001")));
            return await db.SaveChangesAsync();
        });
        var repairs = (await manager.GetOkAsync<IReadOnlyList<CostCategoryItem>>("buildings/sample-tower/charges/cost-categories")).Single(c => c.NameEn == "Minor repairs").Id;
        var expense = (await manager.PostOkAsync<RecordExpenseResponse>(
            Expenses, new RecordExpenseRequest(DateOnly.FromDateTime(DateTime.UtcNow), repairs, FundCode.ResidentOperating, 100, "Pipe", Contracts.Treasury.PaidFrom.Bank, ProviderId: old), Guid.NewGuid())).Expense.Expense;
        Assert.Equal(Number, expense.PaidTo!.Number);
        await host.WithDbAsync(db =>
        {
            var stored = before.Protect(Number);
            return db.PaidTo.ExecuteUpdateAsync(s => s
                .SetProperty(d => d.Value, stored.Value).SetProperty(d => d.LookupKey, stored.LookupKey).SetProperty(d => d.IsEncrypted, stored.IsEncrypted));
        });

        // Read, and matched with one stored the new way.
        var added = Assert.Single(await manager.PostOkAsync<IReadOnlyList<PaymentDetailItem>>(
            $"{Providers}/{provider}/payment-details",
            new SavePaymentDetailRequest(BankNumberKind.Iban, Number, null, "Sample Holder", true, StaffAccounts.TotpCode(host, "manager"))));
        Assert.Equal((Number, old), (added.Number, Assert.Single(added.SameAs).PartyId!.Value));
        Assert.Equal(Number, await ReadAsync(old));
        Assert.Equal([!encrypts, encrypts], await StatesAsync());

        using var admin = await StaffAccounts.SignInAsync(host, "admin", SetupData.AdminPassword);
        var run = await admin.PostOkAsync<JobRunItem>("system/jobs/BankIdentifierEncryption/run", null);
        Assert.Equal((3, 0), (run.Processed, run.Failed));
        Assert.True(await host.WithDbAsync(db => db.PaidTo.AllAsync(d => d.IsEncrypted == encrypts)));
        Assert.True(await host.WithDbAsync(db => db.MoneyAccountNumbers.AllAsync(d => d.IsEncrypted == encrypts)));
        Assert.Equal(Number, (await manager.GetOkAsync<ExpenseDetails>($"{Expenses}/{expense.Id}")).Expense.PaidTo!.Number);
        Assert.Equal("1002003001", Assert.Single(await manager.GetOkAsync<IReadOnlyList<BankAccountItem>>("buildings/sample-tower/treasury/bank-accounts")).AccountNumber.Number);
        Assert.Equal([encrypts, encrypts], await StatesAsync());
        Assert.Equal(Number, await ReadAsync(old));
        var stored = await host.WithDbAsync(db => db.PaymentDetails.AsNoTracking().OrderBy(d => d.Id).Select(d => new { d.Value, d.LookupKey }).ToListAsync());
        Assert.Equal(stored[0].LookupKey, stored[1].LookupKey);
        Assert.All(stored, s => Assert.Equal(!encrypts, s.Value == Number));

        async Task<long> ProviderAsync(string name) => (await manager.PostOkAsync<SaveProviderResponse>(
            Providers, new SaveProviderRequest(PeopleData.Real(name), null, null, [category], null))).Provider.Party.Id;

        async Task<string?> ReadAsync(long id) => Assert.Single((await manager.GetOkAsync<ProviderDetails>($"{Providers}/{id}")).PaymentDetails).Number;

        Task<List<bool>> StatesAsync() => host.WithDbAsync(db => db.PaymentDetails.AsNoTracking().OrderBy(d => d.Id).Select(d => d.IsEncrypted).ToListAsync());
    }

    private Dictionary<string, string?> Settings(bool encrypts) => new()
    {
        [BankNumberProtector.EncryptSetting] = encrypts ? "true" : "false",
        [BankNumberProtector.HmacKeySetting] = "sample-hmac-key-of-32-characters",
        [BankNumberProtector.KeyRingSetting] = _keys,
    };
}
