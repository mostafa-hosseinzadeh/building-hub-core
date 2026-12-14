using System.Reflection;
using Microsoft.EntityFrameworkCore.Migrations;

namespace BuildingHub.Architecture.Tests;

/// <summary>
/// Every migration exists for both engines (ADR 0017; docs/database/README.md, "Migrations"). SQL Server starts from
/// one baseline that stands for the PostgreSQL migrations made before it was supported; after that, both projects
/// have the same migration names in the same order.
/// </summary>
public sealed class MigrationParityTests
{
    /// <summary>The last PostgreSQL migration the SQL Server baseline stands for.</summary>
    private const string CoveredByBaseline = "20261213180706_AccountsAndScopes";

    [Fact]
    public void Both_engines_have_the_same_migrations_after_the_baseline()
    {
        var postgreSql = Migrations("BuildingHub.Infrastructure.Migrations.PostgreSql");
        var sqlServer = Migrations("BuildingHub.Infrastructure.Migrations.SqlServer");

        Assert.Contains(CoveredByBaseline, postgreSql);
        Assert.Equal("Baseline", Name(sqlServer[0]));
        Assert.Equal(
            postgreSql.Where(id => string.CompareOrdinal(id, CoveredByBaseline) > 0).Select(Name),
            sqlServer.Skip(1).Select(Name));
    }

    private static List<string> Migrations(string assembly) =>
        Assembly.Load(new AssemblyName(assembly)).GetTypes()
            .Where(t => t.IsSubclassOf(typeof(Migration)))
            .Select(t => t.GetCustomAttribute<MigrationAttribute>()!.Id)
            .Order(StringComparer.Ordinal)
            .ToList();

    /// <summary>The name without the timestamp EF Core puts in front of it.</summary>
    private static string Name(string id) => id[(id.IndexOf('_', StringComparison.Ordinal) + 1)..];
}
