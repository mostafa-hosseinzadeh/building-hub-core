using BuildingHub.Infrastructure.Persistence;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace BuildingHub.Integration.Tests.Database;

/// <summary>Every migration applies up and down cleanly (plan step 0.7).</summary>
public sealed class MigrationTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Migrations_go_up_and_back_down()
    {
        var token = TestContext.Current.CancellationToken;
        var options = new DbContextOptionsBuilder<BuildingHubDbContext>()
            .UseBuildingHubDatabase(await postgres.CreateDatabaseAsync())
            .Options;
        await using var db = new BuildingHubDbContext(options);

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

    private static Task<List<string>> SchemasAsync(BuildingHubDbContext db, CancellationToken token) =>
        db.Database.SqlQuery<string>($"""
            SELECT "schema_name" AS "Value" FROM "information_schema"."schemata"
            WHERE "schema_name" NOT IN ('public', 'information_schema') AND "schema_name" NOT LIKE 'pg\_%'
            """).ToListAsync(token);

    private static Task<List<string>> TablesAsync(BuildingHubDbContext db, string schema, CancellationToken token) =>
        db.Database.SqlQuery<string>($"""
            SELECT "table_name" AS "Value" FROM "information_schema"."tables" WHERE "table_schema" = {schema}
            """).ToListAsync(token);
}
