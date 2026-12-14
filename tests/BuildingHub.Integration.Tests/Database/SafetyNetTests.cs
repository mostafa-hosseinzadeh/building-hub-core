using System.Data.Common;
using BuildingHub.Infrastructure.Persistence;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Integration.Tests.Database;

/// <summary>
/// The database's own rules, written to directly: the safety nets hold even when the application is bypassed, on
/// both engines (ADR 0017). Inclusive end dates: a period ending on a day and the next starting the day after do
/// not overlap; starting on the same day does.
/// </summary>
public sealed class SafetyNetTests(DatabaseFixture database) : IAsyncLifetime
{
    private static readonly DateOnly Day = new(2025, 3, 21);
    private static readonly DateTimeOffset Moment = new(2025, 3, 21, 8, 0, 0, TimeSpan.Zero);
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private BuildingHubDbContext _db = null!;
    private long _user;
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
        await _db.Database.ExecuteSqlAsync($"""
            INSERT INTO "Building"."Apartment" ("Number", "IsActive", "CreatedAt") VALUES ('1', {true}, {Moment})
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
    public async Task A_second_building_is_refused()
    {
        await InsertBuildingAsync();

        var error = await Assert.ThrowsAnyAsync<DbException>(InsertBuildingAsync);

        Assert.Contains("IX_Building_Single", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_second_open_management_term_is_refused_but_closed_terms_are_not()
    {
        await InsertTermAsync(Moment.AddDays(-30));
        await InsertTermAsync(null);

        var error = await Assert.ThrowsAnyAsync<DbException>(() => InsertTermAsync(null));

        Assert.Contains("IX_ManagementTerm_Open", error.Message, StringComparison.Ordinal);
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
    public async Task One_role_never_overlaps_for_a_user_but_other_roles_may()
    {
        await InsertRoleAsync("Manager", Day, null);
        await InsertRoleAsync("Owner", Day, null);

        var error = await Assert.ThrowsAnyAsync<DbException>(() => InsertRoleAsync("Manager", Day.AddDays(100), Day.AddDays(200)));

        DatabaseErrors.AssertOverlap(error, "EX_RoleAssignment_NoOverlap");
    }

    [Fact]
    public async Task Rows_inserted_together_are_checked_against_each_other()
    {
        var error = await Assert.ThrowsAnyAsync<DbException>(() => _db.Database.ExecuteSqlAsync($"""
            INSERT INTO "People"."Headcount" ("ApartmentId", "FromDate", "ToDate", "Count", "CreatedAt")
            VALUES ({_apartment}, {Day}, {Day.AddDays(5)}, 2, {Moment}), ({_apartment}, {Day.AddDays(5)}, NULL, 3, {Moment})
            """, _token));

        DatabaseErrors.AssertOverlap(error, "EX_Headcount_NoOverlap");
    }

    private Task<int> InsertBuildingAsync() => _db.Database.ExecuteSqlAsync($"""
        INSERT INTO "Building"."Building" ("Name", "TimeZone", "FiscalYearStartMonth", "FiscalYearStartDay", "GoLiveDate",
            "DefaultCurrencyUnit", "DefaultDigits", "IsLive", "CreatedAt")
        VALUES ('Sample Building', 'Asia/Tehran', 1, 1, {Day}, 'Irr', 'Western', {false}, {Moment})
        """, _token);

    private Task<int> InsertTermAsync(DateTimeOffset? endedAt) => _db.Database.ExecuteSqlAsync($"""
        INSERT INTO "Access"."ManagementTerm" ("UserId", "StartedAt", "EndedAt", "CreatedAt")
        VALUES ({_user}, {Moment.AddDays(-60)}, {endedAt}, {Moment})
        """, _token);

    private Task<int> InsertHeadcountAsync(DateOnly from, DateOnly? to) => _db.Database.ExecuteSqlAsync($"""
        INSERT INTO "People"."Headcount" ("ApartmentId", "FromDate", "ToDate", "Count", "CreatedAt")
        VALUES ({_apartment}, {from}, {to}, 2, {Moment})
        """, _token);

    private Task<int> InsertVacancyAsync(DateOnly from, DateOnly? to) => _db.Database.ExecuteSqlAsync($"""
        INSERT INTO "People"."VacancyPeriod" ("ApartmentId", "FromDate", "ToDate", "CreatedAt")
        VALUES ({_apartment}, {from}, {to}, {Moment})
        """, _token);

    private Task<int> InsertRoleAsync(string role, DateOnly from, DateOnly? to) => _db.Database.ExecuteSqlAsync($"""
        INSERT INTO "Access"."RoleAssignment" ("UserId", "Role", "FromDate", "ToDate", "CreatedAt")
        VALUES ({_user}, {role}, {from}, {to}, {Moment})
        """, _token);
}
