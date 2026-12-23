using System.Net;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.People;
using BuildingHub.Domain.Access;
using BuildingHub.Integration.Tests.Access;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using static BuildingHub.Integration.Tests.People.PeopleData;

namespace BuildingHub.Integration.Tests.People;

/// <summary>Service providers, payment details and who sees them (R-0027). Synthetic numbers of a bank that does not
/// exist.</summary>
public sealed class ServiceProviderTests(DatabaseFixture database) : IAsyncLifetime
{
    private const string People = "buildings/sample-tower/people";
    private const string Providers = $"{People}/providers";
    private const string OwnDetails = $"{People}/manager-payment-details";
    private const string OtherRoute = "other-tower";
    private const string OtherProviders = $"buildings/{OtherRoute}/people/providers";
    private const string IbanA = "IR59 0990 0000 0000 0100 2003 01";
    private const string IbanB = "IR48 0990 0000 0000 0100 2004 02";

    private AppHost _host = null!;
    private ApiClient _manager = null!;
    private Dictionary<string, long> _categories = null!;

    private string Code => StaffAccounts.TotpCode(_host, "manager");

    public async ValueTask InitializeAsync()
    {
        _host = await AppHost.StartAsync(database);
        await SetupData.RunAsync(_host);
        _manager = await StaffAccounts.SignInAsync(_host, "manager", SetupData.ManagerPassword);
        _categories = (await _manager.GetOkAsync<IReadOnlyList<ServiceCategoryItem>>("service-categories")).ToDictionary(c => c.NameEn, c => c.Id);
    }

    public async ValueTask DisposeAsync()
    {
        _manager.Dispose();
        await _host.DisposeAsync();
    }

    [Fact]
    public async Task The_administrator_adds_categories_to_the_twelve_every_building_starts_with()
    {
        Assert.Equal(12, _categories.Count);
        using var admin = await StaffAccounts.SignInAsync(_host, "admin", SetupData.AdminPassword);
        using var refused = await _manager.PostAsync("platform/service-categories", new AddServiceCategoryRequest("استخر", "Pool"));
        await ApiClient.AssertProblemAsync(refused, HttpStatusCode.Forbidden, "access.forbidden_role");

        var all = await admin.PostOkAsync<IReadOnlyList<ServiceCategoryItem>>("platform/service-categories", new AddServiceCategoryRequest("استخر", "Pool"));
        Assert.Equal(("استخر", "Pool"), (all[^1].NameFa, all[^1].NameEn));
        using var taken = await admin.PostAsync("platform/service-categories", new AddServiceCategoryRequest("باغباني", "POOL"));
        Assert.Equal(["people.category_name_taken", "people.category_name_taken"], await FieldCodesAsync(taken));
    }

    [Fact]
    public async Task A_company_is_recorded_with_contacts_and_found_whatever_the_letter_forms()
    {
        var saved = await _manager.PostOkAsync<SaveProviderResponse>(Providers, Company("شركت آسانسور نمونه", "Elevator servicing", "Plumbing"));
        await _manager.PostOkAsync<SaveProviderResponse>(Providers, Person("Sample Cleaner", "Cleaning"));

        Assert.Equal(("+982100000101", "1 Sample St."), (saved.Provider.Phone, saved.Provider.Address));
        Assert.Equal(["Elevator servicing", "Plumbing"], saved.Provider.Categories.Select(c => c.NameEn));
        Assert.Equal(new ProviderContact("Bahman Farzi", "Technician", "+989120000122"), Assert.Single(saved.Provider.Contacts));
        Assert.Empty(saved.SameName);

        var found = await ListAsync(_manager, "?search=" + Uri.EscapeDataString("شرکت‌اسانسور"));
        Assert.Equal(saved.Provider.Party.Id, Assert.Single(found).Id);
        Assert.Equal("Sample Cleaner", Assert.Single(await ListAsync(_manager, $"?categoryId={_categories["Cleaning"]}")).DisplayName);

        // A second company of the name is accepted, with a warning (FR-3).
        var second = await _manager.PostOkAsync<SaveProviderResponse>(Providers, Company("شرکت آسانسور نمونه", "Elevator servicing"));
        Assert.Equal(saved.Provider.Party.Id, Assert.Single(second.SameName).Id);

        var audit = await _host.WithDbAsync(db => db.AuditEvents.AsNoTracking().FirstAsync(e => e.Action == "parties.provider_created"));
        Assert.DoesNotContain("0101", audit.Changes, StringComparison.Ordinal);

        // A record that turns out to be a person's loses what only a company has.
        await _manager.PostOkAsync<SavePartyResponse>($"{Parties}/{second.Provider.Party.Id}/update", Real("Sample Repairer"));
        var person = await GetAsync(_manager, second.Provider.Party.Id);
        Assert.Equal((null, null), (person.Phone, person.Address));
        Assert.Empty(person.Contacts);
    }

    [Fact]
    public async Task An_owner_becomes_a_provider_too_and_wrong_input_is_told_by_field()
    {
        var owner = await PersonAsync(_manager, "Sample Owner", "09120000123");
        await ApiClient.AssertProblemAsync(await _manager.GetAsync($"{Providers}/{owner}"), HttpStatusCode.NotFound, "http.not_found");

        var saved = await _manager.PostOkAsync<SaveProviderResponse>($"{Providers}/{owner}/update", Person("Sample Owner", "Gardening") with { Party = Real("Sample Owner", "09120000123") });
        Assert.Equal((owner, "+989120000123"), (saved.Provider.Party.Id, saved.Provider.Party.Mobile));

        using var bad = await _manager.PostAsync(Providers, new SaveProviderRequest(Real("Sample Two"), "02100000101", null, [], [new(null, null, "x")]));
        Assert.Equal(["categoryIds", "contacts", "phone"], (await FieldsAsync(bad)).Order());
        using var unknown = await _manager.PostAsync(Providers, Person("Sample Two", "Cleaning") with { CategoryIds = [987654] });
        Assert.Equal(["categoryIds"], await FieldsAsync(unknown));
    }

    [Fact]
    [Trait("AC", "R-0027.AC-1")]
    [Trait("AC", "R-0027.AC-2")]
    [Trait("AC", "R-0027.AC-3")]
    public async Task Another_building_shares_nothing_of_a_provider()
    {
        using var other = await OtherManagerAsync();
        var a = await ProviderAsync("Sample Cleaner", "09120000121");
        await AddDetailAsync(a, IbanA);
        await _manager.PostOkAsync<SaveProviderResponse>(Providers, Company("Sample Lift Co", "Elevator servicing"));

        // AC-2: the company is not found from the other building. AC-1: the same person gets a record of its own.
        Assert.Empty(await ListAsync(other, "?search=Sample", OtherProviders));
        var created = (await other.PostOkAsync<SaveProviderResponse>(OtherProviders, Person("Sample Cleaner", "Gardening") with { Party = Real("Sample Cleaner", "09120000121") })).Provider;
        Assert.NotEqual(a, created.Party.Id);
        Assert.Empty(created.PaymentDetails);
        Assert.Equal(["Gardening"], created.Categories.Select(c => c.NameEn));

        // AC-3: each building pays its own IBAN.
        var b = created.Party.Id;
        var otherDetail = Assert.Single(await other.PostOkAsync<IReadOnlyList<PaymentDetailItem>>(
            $"{OtherProviders}/{b}/payment-details", Iban(IbanA) with { TotpCode = StaffAccounts.TotpCode(_host, "othermanager") }));
        Assert.Empty(otherDetail.SameAs);
        var mine = Assert.Single((await GetAsync(_manager, a)).PaymentDetails);
        await _manager.PostOkAsync<IReadOnlyList<PaymentDetailItem>>($"{Providers}/{a}/payment-details/{mine.Id}/update", Iban(IbanB));
        Assert.Equal("IR590990000000000100200301", Assert.Single((await other.GetOkAsync<ProviderDetails>($"{OtherProviders}/{b}")).PaymentDetails).Number);
        using var foreign = await other.PostAsync($"{OtherProviders}/{b}/payment-details/{mine.Id}/delete", new PaymentDetailCodeRequest(StaffAccounts.TotpCode(_host, "othermanager")));
        await ApiClient.AssertProblemAsync(foreign, HttpStatusCode.NotFound, "http.not_found");
    }

    [Fact]
    public async Task Payment_details_need_a_code_and_one_of_them_is_the_default()
    {
        var provider = await ProviderAsync("Sample Cleaner");
        var path = $"{Providers}/{provider}/payment-details";
        using var missing = await _manager.PostAsync(path, Iban(IbanA) with { TotpCode = null });
        Assert.Equal(["validation.required"], await FieldCodesAsync(missing));
        using var wrong = await _manager.PostAsync(path, Iban(IbanA) with { TotpCode = Code == "000000" ? "111111" : "000000" });
        Assert.Equal(["access.totp_invalid"], await FieldCodesAsync(wrong));
        Assert.Empty((await GetAsync(_manager, provider)).PaymentDetails);

        // The first is the default whatever is asked; wrong check digits are only a warning (R-0020 FR-3).
        var first = Assert.Single(await _manager.PostOkAsync<IReadOnlyList<PaymentDetailItem>>(path, Iban("IR59 0990 0000 0000 0100 2003 09") with { IsDefault = false }));
        Assert.True(first is { IsDefault: true, CheckDigitsWrong: true });
        var card = new SavePaymentDetailRequest(BankNumberKind.Card, "6219860000000018", null, "Sample Cleaner", true, Code);
        var two = await _manager.PostOkAsync<IReadOnlyList<PaymentDetailItem>>(path, card);
        Assert.Equal([false, true], two.Select(d => d.IsDefault));
        using var twice = await _manager.PostAsync(path, card);
        Assert.Equal(["validation.duplicate"], await FieldCodesAsync(twice));

        // The default stays while there are others.
        using var refused = await _manager.PostAsync($"{path}/{two[1].Id}/delete", new PaymentDetailCodeRequest(Code));
        await ApiClient.AssertProblemAsync(refused, HttpStatusCode.Conflict, "people.payment_detail_is_default");
        using var unset = await _manager.PostAsync($"{path}/{two[1].Id}/update", card with { IsDefault = false });
        Assert.Equal(["people.payment_detail_is_default"], await FieldCodesAsync(unset));
        var swapped = await _manager.PostOkAsync<IReadOnlyList<PaymentDetailItem>>($"{path}/{first.Id}/default", new PaymentDetailCodeRequest(Code));
        Assert.Equal([true, false], swapped.Select(d => d.IsDefault));
        Assert.Single(await _manager.PostOkAsync<IReadOnlyList<PaymentDetailItem>>($"{path}/{two[1].Id}/delete", new PaymentDetailCodeRequest(Code)));
        Assert.Empty(await _manager.PostOkAsync<IReadOnlyList<PaymentDetailItem>>($"{path}/{first.Id}/delete", new PaymentDetailCodeRequest(Code)));
    }

    [Fact]
    public async Task Changes_are_shown_to_the_auditor_for_30_days_with_masked_numbers()
    {
        await StaffAccounts.CreateAsync(_host, "auditor", Role.Auditor);
        using var auditor = await StaffAccounts.SignInAsync(_host, "auditor", StaffAccounts.Password);
        var provider = await ProviderAsync("Sample Cleaner");
        var id = (await AddDetailAsync(provider, IbanA)).Id;
        await _manager.PostOkAsync<IReadOnlyList<PaymentDetailItem>>($"{Providers}/{provider}/payment-details/{id}/update", Iban(IbanB));

        var changes = await auditor.GetOkAsync<IReadOnlyList<PaymentDetailChange>>($"{People}/payment-detail-changes");
        Assert.Equal([PaymentDetailAction.Changed, PaymentDetailAction.Added], changes.Select(c => c.Action));
        var changed = changes[0];
        Assert.Equal(("0301", "0402", true), (changed.From!.Last4, changed.To!.Last4, changed.IsDefault));
        Assert.Equal((provider, "Sample Cleaner", "Sample Manager"), (changed.PartyId!.Value, changed.OwnerName, changed.ChangedByName));
        Assert.Equal(TimeSpan.FromDays(30), changed.ShownUntil - changed.ChangedAt);

        var audited = await _host.WithDbAsync(db => db.AuditEvents.AsNoTracking().Where(e => e.EntityType == "PaymentDetail").Select(e => e.Changes!).ToListAsync());
        Assert.All(audited, c => Assert.DoesNotContain("00200", c, StringComparison.Ordinal));

        _host.Clock.Advance(TimeSpan.FromDays(31));
        using var later = await StaffAccounts.SignInAsync(_host, "auditor", StaffAccounts.Password);
        Assert.Empty(await later.GetOkAsync<IReadOnlyList<PaymentDetailChange>>($"{People}/payment-detail-changes"));
    }

    [Fact]
    public async Task Whole_numbers_are_for_the_manager_and_the_auditor()
    {
        await StaffAccounts.CreateAsync(_host, "auditor", Role.Auditor);
        var provider = await ProviderAsync("Sample Cleaner");
        await AddDetailAsync(provider, IbanA);
        await _manager.PostOkAsync<IReadOnlyList<PaymentDetailItem>>(OwnDetails, Iban(IbanB));

        foreach (var (login, password, sees) in new[] { ("manager", SetupData.ManagerPassword, true), ("auditor", StaffAccounts.Password, true), ("admin", SetupData.AdminPassword, false) })
        {
            using var client = await StaffAccounts.SignInAsync(_host, login, password);
            var number = sees ? "IR590990000000000100200301" : null;
            var detail = Assert.Single((await GetAsync(client, provider)).PaymentDetails);
            Assert.Equal((number, "0301"), (detail.Number, detail.Last4));
            var listed = Assert.Single(await ListAsync(client, "")).DefaultDetail!;
            Assert.Equal((number, "0301"), (listed.Number, listed.Last4));
            var own = Assert.Single(Assert.Single(await client.GetOkAsync<IReadOnlyList<ManagerPaymentDetails>>(OwnDetails)).PaymentDetails);
            Assert.Equal((sees ? "IR480990000000000100200402" : null, "0402"), (own.Number, own.Last4));
        }

        // An owner reads none of it.
        var record = await PersonAsync(_manager, "Sample Owner");
        await _manager.PostOkAsync<CreateTenureResponse>($"{People}/tenures", Ownership(await ApartmentAsync(_host, "1"), Farvardin1403, new CoOwnerShare(record, 100m)));
        await AccountForAsync(_host, record, StaffAccounts.NextPhone(), StaffAccounts.Password);
        var phone = await _host.WithDbAsync(db => db.Parties.Where(p => p.Id == record).Select(p => p.Mobile).SingleAsync());
        using var owner = await StaffAccounts.SignInAsync(_host, phone!, StaffAccounts.Password);
        foreach (var path in new[] { Providers, $"{Providers}/{provider}", OwnDetails, $"{People}/payment-detail-changes" })
        {
            await ApiClient.AssertProblemAsync(await owner.GetAsync(path), HttpStatusCode.Forbidden, "access.forbidden_role");
        }
    }

    [Fact]
    public async Task Only_the_manager_changes_providers_and_payment_details()
    {
        await StaffAccounts.CreateAsync(_host, "auditor", Role.Auditor);
        using var auditor = await StaffAccounts.SignInAsync(_host, "auditor", StaffAccounts.Password);
        var provider = await ProviderAsync("Sample Cleaner");
        var id = (await AddDetailAsync(provider, IbanA)).Id;
        var details = $"{Providers}/{provider}/payment-details";
        foreach (var path in new[]
        {
            Providers, $"{Providers}/{provider}/update", details, $"{details}/{id}/update", $"{details}/{id}/default", $"{details}/{id}/delete",
            OwnDetails, $"{OwnDetails}/{id}/update", $"{OwnDetails}/{id}/default", $"{OwnDetails}/{id}/delete",
        })
        {
            object body = path is Providers || path == $"{Providers}/{provider}/update" ? Person("Sample Cleaner", "Cleaning") : Iban(IbanA);
            using var refused = await auditor.PostAsync(path, body);
            await ApiClient.AssertProblemAsync(refused, HttpStatusCode.Forbidden, "access.forbidden_role");
        }
    }

    [Fact]
    public async Task A_number_of_the_manager_or_a_member_is_warned_about()
    {
        var provider = await ProviderAsync("Sample Cleaner");
        await _manager.PostOkAsync<IReadOnlyList<PaymentDetailItem>>(OwnDetails, Iban(IbanA));
        var warned = await AddDetailAsync(provider, IbanA);
        Assert.Equal(new SameNumberItem(SameNumberOwner.Manager, null, "Sample Manager"), Assert.Single(warned.SameAs));

        var member = await ProviderAsync("Sample Owner");
        await _manager.PostOkAsync<CreateTenureResponse>($"{People}/tenures", Ownership(await ApartmentAsync(_host, "1"), Farvardin1403, new CoOwnerShare(member, 100m)));
        await AddDetailAsync(member, IbanA);
        var again = Assert.Single((await GetAsync(_manager, provider)).PaymentDetails);
        Assert.Equal([SameNumberOwner.Manager, SameNumberOwner.Member], again.SameAs.Select(s => s.Owner));

        // The member's own card shows the other provider, not themselves.
        Assert.Equal([SameNumberOwner.Manager, SameNumberOwner.Provider], Assert.Single((await GetAsync(_manager, member)).PaymentDetails).SameAs.Select(s => s.Owner));
    }

    [Fact]
    public async Task The_next_manager_does_not_get_the_details_of_the_one_before()
    {
        await _manager.PostOkAsync<IReadOnlyList<PaymentDetailItem>>(OwnDetails, Iban(IbanA));
        var next = await StaffAccounts.CreateAsync(_host, "nextmanager", null);
        await _host.WithDbAsync(async db =>
        {
            // What a handover will do (milestone 6).
            await StaffAccounts.ActivateAsync(db, next);
            await db.ManagementTerms.ExecuteUpdateAsync(s => s.SetProperty(t => t.EndedAt, DateTimeOffset.UtcNow));
            db.ManagementTerms.Add(ManagementTerm.StartFirst(next, DateTimeOffset.UtcNow));
            return await db.SaveChangesAsync();
        });

        using var manager = await StaffAccounts.SignInAsync(_host, "nextmanager", StaffAccounts.Password);
        var own = Assert.Single(await manager.GetOkAsync<IReadOnlyList<ManagerPaymentDetails>>(OwnDetails));
        Assert.True(own.IsMine);
        Assert.Empty(own.PaymentDetails);

        // The past manager keeps masked access to their own and changes nothing (FR-9).
        using var past = await StaffAccounts.SignInAsync(_host, "manager", SetupData.ManagerPassword);
        var kept = Assert.Single(await past.GetOkAsync<IReadOnlyList<ManagerPaymentDetails>>(OwnDetails));
        Assert.NotNull(kept.EndedAt);
        Assert.Equal((null, "0301"), (Assert.Single(kept.PaymentDetails).Number, kept.PaymentDetails[0].Last4));
        await ApiClient.AssertProblemAsync(await past.GetAsync(Providers), HttpStatusCode.Forbidden, "access.forbidden_role");
        using var refused = await past.PostAsync(OwnDetails, Iban(IbanB));
        await ApiClient.AssertProblemAsync(refused, HttpStatusCode.Forbidden, "access.forbidden_role");
    }

    [Fact]
    public async Task Merging_companies_needs_a_code_and_moves_what_the_building_pays_with()
    {
        var kept = (await _manager.PostOkAsync<SaveProviderResponse>(Providers, Company("Sample Lift Co", "Elevator servicing") with { Phone = null })).Provider.Party.Id;
        var duplicate = (await _manager.PostOkAsync<SaveProviderResponse>(Providers, Company("Sample Lift", "Elevator servicing", "Plumbing"))).Provider.Party.Id;
        await AddDetailAsync(kept, IbanA);
        await AddDetailAsync(duplicate, IbanA);
        await AddDetailAsync(duplicate, IbanB);

        using var refused = await _manager.PostAsync($"{Parties}/{duplicate}/merge", new MergePartiesRequest(kept));
        Assert.Equal(["totpCode"], await FieldsAsync(refused));
        await _manager.PostOkAsync<PartySummary>($"{Parties}/{duplicate}/merge", new MergePartiesRequest(kept, Code));

        var merged = await GetAsync(_manager, kept);
        Assert.Equal("+982100000101", merged.Phone);
        Assert.Equal(["Elevator servicing", "Plumbing"], merged.Categories.Select(c => c.NameEn));
        Assert.Single(merged.Contacts);
        Assert.Equal([("0301", true), ("0402", false)], merged.PaymentDetails.Select(d => (d.Last4, d.IsDefault)));
        var changes = await _manager.GetOkAsync<IReadOnlyList<PaymentDetailChange>>($"{People}/payment-detail-changes");
        Assert.Equal((PaymentDetailAction.Moved, "0402"), (changes[0].Action, changes[0].To!.Last4));

        // A person's record without payment details still merges without a code; with them it needs one.
        var person = await PersonAsync(_manager, "Sample Cleaner");
        var paid = await ProviderAsync("Sample Cleanr");
        await AddDetailAsync(paid, "6219860000000018", BankNumberKind.Card);
        using var needsCode = await _manager.PostAsync($"{Parties}/{paid}/merge", new MergePartiesRequest(person));
        Assert.Equal(["totpCode"], await FieldsAsync(needsCode));
        await _manager.PostOkAsync<PartySummary>($"{Parties}/{person}/merge", new MergePartiesRequest(paid));
    }

    private static async Task<IReadOnlyList<ProviderSummary>> ListAsync(ApiClient client, string query, string path = Providers) =>
        (await client.GetOkAsync<PagedList<ProviderSummary>>(path + query)).Items;

    private static Task<ProviderDetails> GetAsync(ApiClient client, long id) => client.GetOkAsync<ProviderDetails>($"{Providers}/{id}");

    private static async Task<List<string>> FieldsAsync(HttpResponseMessage response) => await ErrorsAsync(response, "field");

    private static async Task<List<string>> FieldCodesAsync(HttpResponseMessage response) => await ErrorsAsync(response, "code");

    private static async Task<List<string>> ErrorsAsync(HttpResponseMessage response, string property)
    {
        var problem = await ApiClient.AssertProblemAsync(response, HttpStatusCode.BadRequest, "validation.invalid_request");
        return [.. problem.GetProperty("errors").EnumerateArray().Select(e => e.GetProperty(property).GetString()!)];
    }

    private SaveProviderRequest Person(string name, params string[] categories) =>
        new(Real(name), null, null, [.. categories.Select(c => _categories[c])], null);

    private SaveProviderRequest Company(string name, params string[] categories) => new(
        new SavePartyRequest(PartyKind.Legal, null, null, name, null, null, null),
        "021 0000 0101",
        "1 Sample St.",
        [.. categories.Select(c => _categories[c])],
        [new ProviderContact("Bahman Farzi", "Technician", "0912 000 0122")]);

    private async Task<long> ProviderAsync(string name, string? mobile = null) =>
        (await _manager.PostOkAsync<SaveProviderResponse>(Providers, Person(name, "Cleaning") with { Party = Real(name, mobile) })).Provider.Party.Id;

    private SavePaymentDetailRequest Iban(string number) => new(BankNumberKind.Iban, number, null, "Sample Holder", true, Code);

    private async Task<PaymentDetailItem> AddDetailAsync(long provider, string number, BankNumberKind kind = BankNumberKind.Iban) =>
        (await _manager.PostOkAsync<IReadOnlyList<PaymentDetailItem>>($"{Providers}/{provider}/payment-details", Iban(number) with { Kind = kind }))[^1];

    private async Task<ApiClient> OtherManagerAsync()
    {
        var id = await StaffAccounts.CreateAsync(_host, "othermanager", null);
        await SetupData.CreateBuildingAsync(_host, id, SetupData.Building(OtherRoute, "Other Tower"));
        return await StaffAccounts.SignInAsync(_host, "othermanager", StaffAccounts.Password);
    }
}
