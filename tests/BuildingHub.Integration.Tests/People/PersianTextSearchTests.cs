using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Ledger;
using BuildingHub.Contracts.People;
using BuildingHub.Contracts.Tenancy;
using BuildingHub.Integration.Tests.Access;
using BuildingHub.Integration.Tests.Infrastructure;

namespace BuildingHub.Integration.Tests.People;

/// <summary>Text typed on an Arabic keyboard is stored with Persian letters and found with either, and a half-space is
/// found with a space and the other way round. Escapes, because the letters look the same.</summary>
public sealed class PersianTextSearchTests(DatabaseFixture database) : IAsyncLifetime
{
    // "ketab-ha-ye 12" with Arabic kaf, yeh and digits; stored; and three ways to look for it.
    private const string Typed = "\u0643\u062A\u0627\u0628\u200C\u0647\u0627\u064A \u0661\u0662";
    private const string Stored = "\u06A9\u062A\u0627\u0628\u200C\u0647\u0627\u06CC 12";

    private static readonly string[] Phrases = [Typed, Stored, "\u0643\u062A\u0627\u0628 \u0647\u0627\u06CC \u06F1\u06F2"];

    private AppHost _host = null!;
    private ApiClient _manager = null!;
    private ApiClient _admin = null!;

    public async ValueTask InitializeAsync()
    {
        _host = await AppHost.StartAsync(database);
        await SetupData.RunAsync(_host);
        await SetupData.StartBooksAsync(_host, new DateOnly(2026, 3, 21));
        _manager = await StaffAccounts.SignInAsync(_host, "manager", SetupData.ManagerPassword);
        _admin = await StaffAccounts.SignInAsync(_host, "admin", SetupData.AdminPassword);
    }

    public async ValueTask DisposeAsync()
    {
        _manager.Dispose();
        _admin.Dispose();
        await _host.DisposeAsync();
    }

    [Fact]
    public async Task Every_search_finds_text_whatever_the_keyboard()
    {
        await _manager.PostOkAsync<SavePartyResponse>("buildings/sample-tower/people/parties", new SavePartyRequest(PartyKind.Legal, null, null, Typed, null, null, null));
        await _manager.PostOkAsync<JournalEntryDetails>(
            "buildings/sample-tower/ledger/entries",
            new PostAdjustingEntryRequest(new DateOnly(2026, 3, 22), Typed, [new AdjustingLine("5900", FundCode.ResidentOperating, 100, 0), new AdjustingLine("5200", FundCode.ResidentOperating, 0, 100)]),
            Guid.NewGuid());
        var owner = await StaffAccounts.CreateAsync(_host, "typist", null);
        await SetupData.CreateBuildingAsync(_host, owner, SetupData.Building("typed-tower", Typed));
        await SetupData.CreateAccountAsync(_host, new NewAccount("typed", Typed, "0912 000 0777", null, SetupData.ManagerPassword));

        foreach (var phrase in Phrases)
        {
            var search = "?search=" + Uri.EscapeDataString(phrase);
            Assert.Equal(Stored, Assert.Single((await _manager.GetOkAsync<PagedList<PartySummary>>("buildings/sample-tower/people/parties" + search)).Items).DisplayName);
            Assert.Equal(Stored, Assert.Single((await _manager.GetOkAsync<PagedList<JournalEntryItem>>("buildings/sample-tower/ledger/entries" + search)).Items).Description);
            Assert.Equal(Stored, Assert.Single((await _admin.GetOkAsync<PagedList<PlatformBuildingSummary>>("platform/buildings" + search)).Items).Name);
            Assert.Equal(Stored, Assert.Single((await _admin.GetOkAsync<PagedList<UserSummary>>("access/users" + search)).Items).DisplayName);
        }
    }
}
