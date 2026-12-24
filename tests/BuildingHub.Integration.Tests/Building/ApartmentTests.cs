using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Common;
using BuildingHub.Integration.Tests.Access;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Integration.Tests.Building;

/// <summary>Apartments and their dated attributes (R-0001 FR-2, FR-3).</summary>
public sealed class ApartmentTests(DatabaseFixture database) : IAsyncLifetime
{
    // 1404/01/01, 1404/06/31 and 1404/07/01 in the official calendar.
    private static readonly DateOnly Farvardin1404 = new(2025, 3, 21);
    private static readonly DateOnly LastOfShahrivar1404 = new(2025, 9, 22);
    private static readonly DateOnly Mehr1404 = new(2025, 9, 23);

    private AppHost _host = null!;
    private ApiClient _manager = null!;

    public async ValueTask InitializeAsync()
    {
        _host = await AppHost.StartAsync(database);
        await SetupData.RunAsync(_host);
        _manager = await StaffAccounts.SignInAsync(_host, "manager", SetupData.ManagerPassword);
    }

    public async ValueTask DisposeAsync()
    {
        _manager.Dispose();
        await _host.DisposeAsync();
    }

    [Fact]
    public async Task The_manageristrator_creates_an_apartment_and_the_action_is_audited()
    {
        var created = await CreateAsync("۱۲a", area: 112.35m);

        Assert.Equal("12A", created.Apartment.Number);
        Assert.Equal(112.35m, created.Apartment.Area);
        Assert.Equal(4, created.History.Count);
        var audit = await _host.WithDbAsync(db => db.AuditEvents.AsNoTracking().SingleAsync(e => e.Action == "building.apartment_created"));
        Assert.Equal("Manager", audit.ActingRole);
        Assert.Equal(created.Apartment.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), audit.EntityId);
    }

    [Fact]
    [Trait("AC", "R-0001.AC-2")]
    public async Task A_second_apartment_with_the_same_number_is_refused()
    {
        await CreateAsync("5");

        using var duplicate = await _manager.PostAsync("buildings/sample-tower/apartments", Request(" ۵ "));
        await ApiClient.AssertProblemAsync(duplicate, HttpStatusCode.Conflict, "building.apartment_number_taken");

        var other = await CreateAsync("6");
        using var renamed = await _manager.PostAsync($"buildings/sample-tower/apartments/{other.Apartment.Id}/update", new UpdateApartmentRequest("5", 1, null));
        await ApiClient.AssertProblemAsync(renamed, HttpStatusCode.Conflict, "building.apartment_number_taken");
    }

    [Theory]
    [Trait("AC", "R-0001.AC-3")]
    [InlineData(0)]
    [InlineData(-10)]
    public async Task An_area_of_zero_or_less_is_a_field_error(decimal area)
    {
        using var response = await _manager.PostAsync("buildings/sample-tower/apartments", Request("7", area));

        var problem = await ApiClient.AssertProblemAsync(response, HttpStatusCode.BadRequest, "validation.invalid_request");
        var error = Assert.Single(problem.GetProperty("errors").EnumerateArray());
        Assert.Equal("area", error.GetProperty("field").GetString());
        Assert.Equal("validation.must_be_positive", error.GetProperty("code").GetString());
    }

    [Fact]
    [Trait("AC", "R-0001.AC-4")]
    public async Task The_area_valid_on_a_date_is_used_for_that_date()
    {
        var apartment = await CreateAsync("8", area: 80m);

        await _manager.PostOkAsync<ApartmentDetails>(
            $"buildings/sample-tower/apartments/{apartment.Apartment.Id}/attributes",
            new SetApartmentAttributesRequest(95m, 1, 0, 1m, Mehr1404));

        Assert.Equal(80m, (await GetAsync(apartment.Apartment.Id, LastOfShahrivar1404)).Apartment.Area);
        var mehr = await GetAsync(apartment.Apartment.Id, Mehr1404);
        Assert.Equal(95m, mehr.Apartment.Area);
        Assert.Contains(mehr.History, h => h.Measure == ApartmentMeasure.Area && h.Value == 80m && h.EffectiveTo == LastOfShahrivar1404);
        var list = await _manager.Http.GetFromJsonAsync<PagedList<ApartmentSummary>>(
            "/api/buildinghub/v1/buildings/sample-tower/apartments?sort=number&asOf=2025-09-22",
            TestContext.Current.CancellationToken);
        Assert.Equal(80m, list!.Items.Single(a => a.Number == "8").Area);
    }

    /// <summary>The custom ratio of R-0008 FR-3 is dated like the other attributes, on both engines.</summary>
    [Fact]
    public async Task The_custom_ratio_is_kept_with_its_history()
    {
        var apartment = await CreateAsync("11");
        var path = $"buildings/sample-tower/apartments/{apartment.Apartment.Id}/attributes";

        await _manager.PostOkAsync<ApartmentDetails>(path, new SetApartmentAttributesRequest(80m, 1, 0, 2.25m, Mehr1404));
        using var zero = await _manager.PostAsync(path, new SetApartmentAttributesRequest(80m, 1, 0, 0m, Mehr1404));

        Assert.Equal(1m, (await GetAsync(apartment.Apartment.Id, LastOfShahrivar1404)).Apartment.Ratio);
        Assert.Equal(2.25m, (await GetAsync(apartment.Apartment.Id, Mehr1404)).Apartment.Ratio);
        var problem = await ApiClient.AssertProblemAsync(zero, HttpStatusCode.BadRequest, "validation.invalid_request");
        Assert.Equal("ratio", Assert.Single(problem.GetProperty("errors").EnumerateArray()).GetProperty("field").GetString());
    }

    [Fact]
    public async Task Attribute_history_is_extended_but_not_rewritten()
    {
        var apartment = await CreateAsync("9");
        await _manager.PostOkAsync<ApartmentDetails>($"buildings/sample-tower/apartments/{apartment.Apartment.Id}/attributes", new SetApartmentAttributesRequest(90m, 1, 0, 1m, Mehr1404));

        using var earlier = await _manager.PostAsync(
            $"buildings/sample-tower/apartments/{apartment.Apartment.Id}/attributes",
            new SetApartmentAttributesRequest(85m, 1, 0, 1m, Mehr1404.AddDays(-10)));

        var problem = await ApiClient.AssertProblemAsync(earlier, HttpStatusCode.BadRequest, "validation.invalid_request");
        Assert.Contains("building.effective_date_too_early", problem.GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Overlapping_attribute_values_are_refused_by_the_database()
    {
        var apartment = await CreateAsync("10");

        var error = await Assert.ThrowsAnyAsync<DbException>(() => _host.WithDbAsync(db => db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO "Building"."ApartmentAttributeValue" ("TenantId", "ApartmentId", "Attribute", "Value", "EffectiveFrom", "CreatedAt")
            VALUES ((SELECT "Id" FROM "Tenancy"."Tenant"), {apartment.Apartment.Id}, 'Area', 70, {Mehr1404}, {DateTimeOffset.UtcNow})
            """,
            TestContext.Current.CancellationToken)));

        DatabaseErrors.AssertOverlap(error, "EX_ApartmentAttributeValue_NoOverlap");
    }

    [Fact]
    public async Task Apartments_are_deactivated_and_filtered()
    {
        var apartment = await CreateAsync("11");

        var deactivated = await _manager.PostOkAsync<ApartmentDetails>($"buildings/sample-tower/apartments/{apartment.Apartment.Id}/deactivate", null);
        var again = await _manager.PostOkAsync<ApartmentDetails>($"buildings/sample-tower/apartments/{apartment.Apartment.Id}/deactivate", null);

        Assert.False(deactivated.Apartment.IsActive);
        Assert.False(again.Apartment.IsActive);
        var active = await _manager.Http.GetFromJsonAsync<PagedList<ApartmentSummary>>(
            "/api/buildinghub/v1/buildings/sample-tower/apartments?active=true&pageSize=200",
            TestContext.Current.CancellationToken);
        Assert.DoesNotContain(active!.Items, a => a.Id == apartment.Apartment.Id);
        Assert.Equal(1, await _host.WithDbAsync(db => db.AuditEvents.CountAsync(e => e.Action == "building.apartment_deactivated")));
    }

    [Fact]
    public async Task Numbers_sort_naturally_and_pages_count_the_total()
    {
        foreach (var number in new[] { "102", "21", "3" })
        {
            await CreateAsync(number);
        }

        var page = await _manager.Http.GetFromJsonAsync<PagedList<ApartmentSummary>>(
            "/api/buildinghub/v1/buildings/sample-tower/apartments?sort=number&dir=asc&page=1&pageSize=2",
            TestContext.Current.CancellationToken);

        Assert.True(page!.Total >= 3);
        Assert.Equal(2, page.Items.Count);
        var all = await _manager.Http.GetFromJsonAsync<PagedList<ApartmentSummary>>(
            "/api/buildinghub/v1/buildings/sample-tower/apartments?sort=number&pageSize=200",
            TestContext.Current.CancellationToken);
        var numbers = all!.Items.Select(a => a.Number).Where(n => n is "102" or "21" or "3").ToList();
        Assert.Equal(["3", "21", "102"], numbers);
    }

    [Theory]
    [InlineData("sort=area")]
    [InlineData("dir=up")]
    [InlineData("pageSize=201")]
    [InlineData("page=0")]
    public async Task Bad_list_parameters_are_field_errors(string query)
    {
        using var response = await _manager.GetAsync("buildings/sample-tower/apartments?" + query);

        await ApiClient.AssertProblemAsync(response, HttpStatusCode.BadRequest, "validation.invalid_request");
    }

    [Fact]
    public async Task An_unknown_apartment_is_not_found()
    {
        using var response = await _manager.GetAsync("buildings/sample-tower/apartments/999999");

        await ApiClient.AssertProblemAsync(response, HttpStatusCode.NotFound, "http.not_found");
    }

    private static CreateApartmentRequest Request(string number, decimal area = 80m) =>
        new(number, 1, null, area, 1, 0, 1m, Farvardin1404);

    private Task<ApartmentDetails> CreateAsync(string number, decimal area = 80m) =>
        _manager.PostOkAsync<ApartmentDetails>("buildings/sample-tower/apartments", Request(number, area));

    private async Task<ApartmentDetails> GetAsync(long id, DateOnly asOf) =>
        (await _manager.Http.GetFromJsonAsync<ApartmentDetails>(
            $"/api/buildinghub/v1/buildings/sample-tower/apartments/{id}?asOf={asOf:yyyy-MM-dd}",
            TestContext.Current.CancellationToken))!;
}
