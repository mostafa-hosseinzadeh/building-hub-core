using Microsoft.EntityFrameworkCore;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;

namespace BuildingHub.Infrastructure.Persistence;

public static class DatabaseOptions
{
    public const string ConnectionStringName = "BuildingHub";
    public const string MigrationsAssembly = "BuildingHub.Infrastructure.Migrations.PostgreSql";

    /// <summary>Npgsql settings shared by the application, the migration runner and design-time tools.</summary>
    public static void ConfigureNpgsql(NpgsqlDbContextOptionsBuilder npgsql)
    {
        ArgumentNullException.ThrowIfNull(npgsql);
        npgsql.MigrationsAssembly(MigrationsAssembly);
        npgsql.MigrationsHistoryTable("MigrationHistory", "System");
        npgsql.EnableRetryOnFailure(maxRetryCount: 3);
    }

    public static DbContextOptionsBuilder UseBuildingHubDatabase(this DbContextOptionsBuilder builder, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.UseNpgsql(connectionString, ConfigureNpgsql);
    }

    public static DbContextOptionsBuilder<TContext> UseBuildingHubDatabase<TContext>(this DbContextOptionsBuilder<TContext> builder, string connectionString)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.UseNpgsql(connectionString, ConfigureNpgsql);
    }
}
