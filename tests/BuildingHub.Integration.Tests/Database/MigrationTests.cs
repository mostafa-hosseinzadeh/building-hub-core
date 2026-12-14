using BuildingHub.Infrastructure.Persistence;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace BuildingHub.Integration.Tests.Database;

/// <summary>Every migration applies up and down cleanly (plan step 0.7).</summary>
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
