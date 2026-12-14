using System.Data.Common;
using BuildingHub.Infrastructure.Persistence;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Integration.Tests.Database;

/// <summary>
/// The database's own rules, written to directly: the safety nets hold even when the application is bypassed, on
/// both engines (ADR 0017). Two buildings share the database (ADR 0020): each rule holds per building, and no row
/// refers to a row of another building. Inclusive end dates: a period ending on a day and the next starting the day
/// after do not overlap; starting on the same day does.
/// </summary>
public sealed class SafetyNetTests(DatabaseFixture database) : IAsyncLifetime
{
    private static readonly DateOnly Day = new(2025, 3, 21);
    private static readonly DateTimeOffset Moment = new(2025, 3, 21, 8, 0, 0, TimeSpan.Zero);
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private BuildingHubDbContext _db = null!;
    private long _user;
    private long _tenantA;
    private long _tenantB;
    private long _apartment;

    public async ValueTask InitializeAsync()
    {
        _db = new BuildingHubDbContext(database.Options(await database.CreateMigratedDatabaseAsync()));
        await _db.Database.ExecuteSqlAsync($"""
            INSERT INTO "Access"."UserAccount" ("DisplayName", "CreatedAt", "EmailConfirmed", "PhoneNumber", "PhoneNumberConfirmed",
                "TwoFactorEnabled", "LockoutEnabled", "AccessFailedCount")
            VALUES ('Sample User', {Moment}, {false}, '+989120000001', {false}, {false}, {true}, 0)
            """, _token);
        _user = await _db.Database.SqlQuery<long>($"""SELECT "Id" AS "Value" FROM "Access"."UserAccount" """).SingleAsync(_token);
        _tenantA = await InsertTenantAsync("tower-a");
        _tenantB = await InsertTenantAsync("tower-b");
        await _db.Database.ExecuteSqlAsync($"""
            INSERT INTO "Building"."Apartment" ("TenantId", "Number", "IsActive", "CreatedAt") VALUES ({_tenantA}, '1', {true}, {Moment})
            """, _token);
        _apartment = await _db.Database.SqlQuery<long>($"""SELECT "Id" AS "Value" FROM "Building"."Apartment" """).SingleAsync(_token);
    }

    public async ValueTask DisposeAsync() => await _db.DisposeAsync();

    [Fact]
    public void The_engine_is_the_one_asked_for()
    {
        Assert.Equal(database.OnSqlServer, _db.Database.IsSqlServer());
        Assert.Equal(!database.OnSqlServer, _db.Database.IsNpgsql());
    }

    [Fact]
    public async Task Routes_are_unique_and_lower_case()
    {
        var taken = await Assert.ThrowsAnyAsync<DbException>(() => InsertTenantAsync("tower-a"));
        var upper = await Assert.ThrowsAnyAsync<DbException>(() => InsertTenantAsync("Tower-C"));

        Assert.Contains("IX_Tenant_Route", taken.Message, StringComparison.Ordinal);
        Assert.Contains("CK_Tenant_Route", upper.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Each_tenant_has_one_building()
    {
        await InsertBuildingAsync(_tenantA);
        await InsertBuildingAsync(_tenantB);

        var error = await Assert.ThrowsAnyAsync<DbException>(() => InsertBuildingAsync(_tenantA));

        Assert.Contains("IX_Building_Single", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Each_building_has_one_open_management_term_but_closed_terms_are_not_limited()
    {
        await InsertTermAsync(_tenantA, Moment.AddDays(-30));
        await InsertTermAsync(_tenantA, null);
        await InsertTermAsync(_tenantB, null);

        var error = await Assert.ThrowsAnyAsync<DbException>(() => InsertTermAsync(_tenantA, null));

        Assert.Contains("IX_ManagementTerm_Open", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_row_never_refers_to_a_row_of_another_building()
    {
        var error = await Assert.ThrowsAnyAsync<DbException>(() => InsertHeadcountAsync(Day, null, _tenantB));

        Assert.Contains("FK_Headcount_Apartment_TenantId_ApartmentId", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Headcounts_may_follow_each_other_but_not_overlap()
    {
        await InsertHeadcountAsync(Day, Day.AddDays(9));
        await InsertHeadcountAsync(Day.AddDays(10), null);

        var error = await Assert.ThrowsAnyAsync<DbException>(() => InsertHeadcountAsync(Day.AddDays(9), Day.AddDays(9)));

        DatabaseErrors.AssertOverlap(error, "EX_Headcount_NoOverlap");
    }

    [Fact]
    public async Task An_update_that_makes_an_overlap_is_refused()
    {
        await InsertVacancyAsync(Day, Day.AddDays(9));
        await InsertVacancyAsync(Day.AddDays(20), Day.AddDays(29));

        var error = await Assert.ThrowsAnyAsync<DbException>(() => _db.Database.ExecuteSqlAsync($"""
            UPDATE "People"."VacancyPeriod" SET "ToDate" = NULL WHERE "FromDate" = {Day}
            """, _token));

        DatabaseErrors.AssertOverlap(error, "EX_VacancyPeriod_NoOverlap");
    }

    [Fact]
    public async Task One_role_never_overlaps_for_a_user_in_a_building_but_may_in_another()
    {
        await InsertRoleAsync("Auditor", _tenantA, Day, null);
        await InsertRoleAsync("Owner", _tenantA, Day, null);
        await InsertRoleAsync("Auditor", _tenantB, Day, null);
        await InsertRoleAsync("Administrator", null, Day, null);

        var inBuilding = await Assert.ThrowsAnyAsync<DbException>(() => InsertRoleAsync("Auditor", _tenantA, Day.AddDays(100), Day.AddDays(200)));
        var onPlatform = await Assert.ThrowsAnyAsync<DbException>(() => InsertRoleAsync("Administrator", null, Day.AddDays(100), null));

        DatabaseErrors.AssertOverlap(inBuilding, "EX_RoleAssignment_NoOverlap");
        DatabaseErrors.AssertOverlap(onPlatform, "EX_RoleAssignment_NoOverlap");
    }

    [Fact]
    public async Task The_administrator_is_a_platform_role_and_the_others_are_building_roles()
    {
        var administrator = await Assert.ThrowsAnyAsync<DbException>(() => InsertRoleAsync("Administrator", _tenantA, Day, null));
        var auditor = await Assert.ThrowsAnyAsync<DbException>(() => InsertRoleAsync("Auditor", null, Day, null));

        Assert.Contains("CK_RoleAssignment_Tenant", administrator.Message, StringComparison.Ordinal);
        Assert.Contains("CK_RoleAssignment_Tenant", auditor.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rows_inserted_together_are_checked_against_each_other()
    {
        var error = await Assert.ThrowsAnyAsync<DbException>(() => _db.Database.ExecuteSqlAsync($"""
            INSERT INTO "People"."Headcount" ("TenantId", "ApartmentId", "FromDate", "ToDate", "Count", "CreatedAt")
            VALUES ({_tenantA}, {_apartment}, {Day}, {Day.AddDays(5)}, 2, {Moment}), ({_tenantA}, {_apartment}, {Day.AddDays(5)}, NULL, 3, {Moment})
            """, _token));

        DatabaseErrors.AssertOverlap(error, "EX_Headcount_NoOverlap");
    }

    private async Task<long> InsertTenantAsync(string route)
    {
        await _db.Database.ExecuteSqlAsync($"""
            INSERT INTO "Tenancy"."Tenant" ("Route", "Status", "CreatedAt") VALUES ({route}, 'Active', {Moment})
            """, _token);
        return await _db.Database.SqlQuery<long>($"""SELECT "Id" AS "Value" FROM "Tenancy"."Tenant" WHERE "Route" = {route}""").SingleAsync(_token);
    }

    private Task<int> InsertBuildingAsync(long tenant) => _db.Database.ExecuteSqlAsync($"""
        INSERT INTO "Building"."Building" ("TenantId", "Name", "TimeZone", "FiscalYearStartMonth", "FiscalYearStartDay", "GoLiveDate",
            "DefaultCurrencyUnit", "DefaultDigits", "IsLive", "CreatedAt")
        VALUES ({tenant}, 'Sample Building', 'Asia/Tehran', 1, 1, {Day}, 'Irr', 'Western', {false}, {Moment})
        """, _token);

    private Task<int> InsertTermAsync(long tenant, DateTimeOffset? endedAt) => _db.Database.ExecuteSqlAsync($"""
        INSERT INTO "Access"."ManagementTerm" ("TenantId", "UserId", "StartedAt", "EndedAt", "CreatedAt")
        VALUES ({tenant}, {_user}, {Moment.AddDays(-60)}, {endedAt}, {Moment})
        """, _token);

    private Task<int> InsertHeadcountAsync(DateOnly from, DateOnly? to, long? tenant = null) => _db.Database.ExecuteSqlAsync($"""
        INSERT INTO "People"."Headcount" ("TenantId", "ApartmentId", "FromDate", "ToDate", "Count", "CreatedAt")
        VALUES ({tenant ?? _tenantA}, {_apartment}, {from}, {to}, 2, {Moment})
        """, _token);

    private Task<int> InsertVacancyAsync(DateOnly from, DateOnly? to) => _db.Database.ExecuteSqlAsync($"""
        INSERT INTO "People"."VacancyPeriod" ("TenantId", "ApartmentId", "FromDate", "ToDate", "CreatedAt")
        VALUES ({_tenantA}, {_apartment}, {from}, {to}, {Moment})
        """, _token);

    private Task<int> InsertRoleAsync(string role, long? tenant, DateOnly from, DateOnly? to) => _db.Database.ExecuteSqlAsync($"""
        INSERT INTO "Access"."RoleAssignment" ("TenantId", "UserId", "Role", "FromDate", "ToDate", "CreatedAt")
        VALUES ({tenant}, {_user}, {role}, {from}, {to}, {Moment})
        """, _token);
}
