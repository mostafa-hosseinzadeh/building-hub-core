using BuildingHub.Infrastructure.Persistence;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace BuildingHub.Integration.Tests.Database;

/// <summary>Every migration applies up and down cleanly (plan step 0.7), and moves existing data along.</summary>
public sealed class MigrationTests(DatabaseFixture database)
{
    [Fact]
    public async Task Migrations_go_up_and_back_down()
    {
        var token = TestContext.Current.CancellationToken;
        await using var db = new BuildingHubDbContext(database.Options(await database.CreateDatabaseAsync()));

        await db.Database.MigrateAsync(token);
        Assert.Empty(await db.Database.GetPendingMigrationsAsync(token));
        Assert.Equal(BuildingHubDbContext.Schemas.Order(), (await SchemasAsync(db, token)).Order());
        Assert.Contains("MigrationHistory", await TablesAsync(db, "System", token));

        await db.GetService<IMigrator>().MigrateAsync(Migration.InitialDatabase, cancellationToken: token);
        Assert.Equal(["System"], await SchemasAsync(db, token));
        Assert.Equal(db.Database.GetMigrations(), await db.Database.GetPendingMigrationsAsync(token));

        await db.Database.MigrateAsync(token);
        Assert.Empty(await db.Database.GetPendingMigrationsAsync(token));
    }

    /// <summary>The idempotent script shipped in the Windows package (R-0022 FR-7) builds the same database on an empty
    /// one, and running it again changes nothing.</summary>
    [Fact]
    public async Task The_idempotent_script_builds_the_database_and_can_run_again()
    {
        var token = TestContext.Current.CancellationToken;
        await using var db = new BuildingHubDbContext(database.Options(await database.CreateDatabaseAsync()));
        var script = db.GetService<IMigrator>().GenerateScript(options: MigrationsSqlGenerationOptions.Idempotent);
        var batches = db.Database.IsSqlServer()
            ? System.Text.RegularExpressions.Regex.Split(script, @"^\s*GO\s*$", System.Text.RegularExpressions.RegexOptions.Multiline)
            : [script];

        for (var run = 0; run < 2; run++)
        {
            var connection = db.Database.GetDbConnection();
            await connection.OpenAsync(token);
            try
            {
                foreach (var batch in batches.Where(b => !string.IsNullOrWhiteSpace(b)))
                {
                    await using var command = connection.CreateCommand();
                    command.CommandText = batch;
                    await command.ExecuteNonQueryAsync(token);
                }
            }
            finally
            {
                await connection.CloseAsync();
            }
        }

        Assert.Empty(await db.Database.GetPendingMigrationsAsync(token));
        Assert.Equal(BuildingHubDbContext.Schemas.Order(), (await SchemasAsync(db, token)).Order());
    }

    [Fact]
    public async Task The_building_of_an_existing_installation_becomes_its_first_tenant()
    {
        var token = TestContext.Current.CancellationToken;
        await using var db = new BuildingHubDbContext(database.Options(await database.CreateDatabaseAsync()));
        var migrations = db.Database.GetMigrations().ToList();
        var beforeTenancy = migrations[migrations.FindIndex(m => m.EndsWith("_Tenancy", StringComparison.Ordinal)) - 1];
        await db.GetService<IMigrator>().MigrateAsync(beforeTenancy, cancellationToken: token);
        var moment = new DateTimeOffset(2025, 3, 21, 8, 0, 0, TimeSpan.Zero);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO "Access"."UserAccount" ("DisplayName", "CreatedAt", "EmailConfirmed", "PhoneNumber", "PhoneNumberConfirmed",
                "TwoFactorEnabled", "LockoutEnabled", "AccessFailedCount")
            VALUES ('Sample User', {moment}, {false}, '+989120000001', {false}, {false}, {true}, 0)
            """, token);
        var user = await db.Database.SqlQuery<long>($"""SELECT "Id" AS "Value" FROM "Access"."UserAccount" """).SingleAsync(token);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO "Building"."Building" ("Name", "TimeZone", "FiscalYearStartMonth", "FiscalYearStartDay", "GoLiveDate",
                "DefaultCurrencyUnit", "DefaultDigits", "IsLive", "CreatedAt")
            VALUES ('Sample Building', 'Asia/Tehran', 1, 1, {new DateOnly(2025, 3, 21)}, 'Irr', 'Western', {false}, {moment})
            """, token);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO "Building"."Apartment" ("Number", "IsActive", "CreatedAt") VALUES ('1', {true}, {moment})
            """, token);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO "Access"."ManagementTerm" ("UserId", "StartedAt", "CreatedAt") VALUES ({user}, {moment}, {moment})
            """, token);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO "Access"."RoleAssignment" ("UserId", "Role", "FromDate", "CreatedAt")
            VALUES ({user}, 'Administrator', {new DateOnly(2025, 3, 21)}, {moment}), ({user}, 'Auditor', {new DateOnly(2025, 3, 21)}, {moment})
            """, token);

        // Up to the migration before blocks (M3 step 3.1): from there on an apartment needs a block, and data is not
        // converted before 1.0.
        await db.GetService<IMigrator>().MigrateAsync(
            migrations[migrations.FindIndex(m => m.EndsWith("_Blocks", StringComparison.Ordinal)) - 1], cancellationToken: token);

        var tenant = await db.Tenants.SingleAsync(token);
        Assert.Equal("building-1", tenant.Route);
        Assert.Equal(tenant.Id, await db.Buildings.IgnoreQueryFilters().Select(b => b.TenantId).SingleAsync(token));
        Assert.Equal(tenant.Id, await db.Database.SqlQuery<long>($"""SELECT "TenantId" AS "Value" FROM "Building"."Apartment" """).SingleAsync(token));
        Assert.Equal(tenant.Id, (await db.ManagementTerms.IgnoreQueryFilters().SingleAsync(token)).TenantId);
        // Step T.3a: building roles belong to records now, so the auditor assignment of an account is deleted, not
        // converted (no data migration before 1.0).
        var role = Assert.Single(await db.RoleAssignments.IgnoreQueryFilters().ToListAsync(token));
        Assert.Equal((Domain.Access.Role.Administrator, (long?)null, (long?)user), (role.Role, role.TenantId, role.UserId));

        // Step T.2: the route joins the route history, and an installation with an administrator is installed.
        var route = await db.TenantRoutes.SingleAsync(token);
        Assert.Equal((tenant.Id, "building-1", (DateTimeOffset?)null), (route.TenantId, route.Route, route.RedirectRemovedAt));
        var settings = await db.PlatformSettings.SingleAsync(token);
        Assert.NotNull(settings.InstalledAt);
        Assert.Equal(60, settings.LookupLimitPerDay);
    }

    /// <summary>The schemas the migrations made, without those each engine brings.</summary>
    private static async Task<List<string>> SchemasAsync(BuildingHubDbContext db, CancellationToken token)
    {
        var all = await db.Database.SqlQuery<string>($"""
            SELECT "schema_name" AS "Value" FROM "information_schema"."schemata"
            """).ToListAsync(token);
        return all.Where(s => !EngineSchemas.Contains(s) && !s.StartsWith("pg_", StringComparison.Ordinal) && !s.StartsWith("db_", StringComparison.Ordinal)).ToList();
    }

    private static readonly HashSet<string> EngineSchemas = ["public", "information_schema", "INFORMATION_SCHEMA", "dbo", "guest", "sys"];

    private static Task<List<string>> TablesAsync(BuildingHubDbContext db, string schema, CancellationToken token) =>
        db.Database.SqlQuery<string>($"""
            SELECT "table_name" AS "Value" FROM "information_schema"."tables" WHERE "table_schema" = {schema}
            """).ToListAsync(token);
}
