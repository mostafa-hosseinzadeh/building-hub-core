using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;

namespace BuildingHub.Infrastructure.Persistence;

/// <summary>The database engines BuildingHub runs on (ADR 0003, ADR 0017).</summary>
public enum DatabaseProvider
{
    /// <summary>PostgreSQL 17, the container target.</summary>
    PostgreSql,

    /// <summary>SQL Server 2019 or later, the Windows shared-hosting target.</summary>
    SqlServer,
}

public static class DatabaseOptions
{
    public const string ConnectionStringName = "BuildingHub";

    /// <summary>The configuration key that selects the engine (<c>Database__Provider</c>); PostgreSQL when unset.</summary>
    public const string ProviderKey = "Database:Provider";

    public const string PostgreSqlMigrationsAssembly = "BuildingHub.Infrastructure.Migrations.PostgreSql";
    public const string SqlServerMigrationsAssembly = "BuildingHub.Infrastructure.Migrations.SqlServer";

    /// <summary>SQL Server 2019 (ADR 0017): the oldest version the T-SQL safety nets are written for.</summary>
    private const int SqlServerCompatibilityLevel = 150;

    /// <summary>Reads <see cref="ProviderKey"/>; an unknown value stops the app at start-up (CONF rules).</summary>
    public static DatabaseProvider GetProvider(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var value = configuration[ProviderKey];
        if (string.IsNullOrWhiteSpace(value))
        {
            return DatabaseProvider.PostgreSql;
        }

        return Enum.TryParse<DatabaseProvider>(value, ignoreCase: true, out var provider) && Enum.IsDefined(provider)
            ? provider
            : throw new InvalidOperationException(
                $"{ProviderKey} must be {nameof(DatabaseProvider.PostgreSql)} or {nameof(DatabaseProvider.SqlServer)}, not '{value}'.");
    }

    /// <summary>Engine settings shared by the application, the migration runner and design-time tools.</summary>
    public static DbContextOptionsBuilder UseBuildingHubDatabase(
        this DbContextOptionsBuilder builder,
        string connectionString,
        DatabaseProvider provider = DatabaseProvider.PostgreSql)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return provider switch
        {
            DatabaseProvider.PostgreSql => builder.UseNpgsql(connectionString, ConfigureNpgsql),
            DatabaseProvider.SqlServer => builder.UseSqlServer(connectionString, ConfigureSqlServer),
            _ => throw new ArgumentOutOfRangeException(nameof(provider), provider, null),
        };
    }

    public static DbContextOptionsBuilder<TContext> UseBuildingHubDatabase<TContext>(
        this DbContextOptionsBuilder<TContext> builder,
        string connectionString,
        DatabaseProvider provider = DatabaseProvider.PostgreSql)
        where TContext : DbContext
    {
        ((DbContextOptionsBuilder)builder).UseBuildingHubDatabase(connectionString, provider);
        return builder;
    }

    private static void ConfigureNpgsql(NpgsqlDbContextOptionsBuilder npgsql)
    {
        npgsql.MigrationsAssembly(PostgreSqlMigrationsAssembly);
        npgsql.MigrationsHistoryTable("MigrationHistory", "System");
        npgsql.EnableRetryOnFailure(maxRetryCount: 3);

        // One query reads one state of the data. Collections are loaded along one path, so rows do not multiply.
        npgsql.UseQuerySplittingBehavior(QuerySplittingBehavior.SingleQuery);
    }

    private static void ConfigureSqlServer(SqlServerDbContextOptionsBuilder sqlServer)
    {
        sqlServer.MigrationsAssembly(SqlServerMigrationsAssembly);
        sqlServer.MigrationsHistoryTable("MigrationHistory", "System");
        sqlServer.EnableRetryOnFailure(maxRetryCount: 3);
        sqlServer.UseQuerySplittingBehavior(QuerySplittingBehavior.SingleQuery);
        sqlServer.UseCompatibilityLevel(SqlServerCompatibilityLevel);
    }
}
