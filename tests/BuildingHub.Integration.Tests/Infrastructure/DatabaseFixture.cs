using BuildingHub.Infrastructure.Persistence;
using BuildingHub.Integration.Tests.Infrastructure;
using DotNet.Testcontainers.Containers;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.MsSql;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(DatabaseFixture))]

namespace BuildingHub.Integration.Tests.Infrastructure;

/// <summary>
/// One disposable database server for the test run, started by Testcontainers (Docker required): PostgreSQL 17 (the
/// host's major version) or SQL Server 2022, chosen by the <c>BUILDINGHUB_TEST_DATABASE</c> environment variable
/// (<c>PostgreSql</c>, the default, or <c>SqlServer</c>; ADR 0017). Each test class creates its own database on it, so
/// classes never share data (TEST-27).
/// </summary>
public sealed class DatabaseFixture : IAsyncLifetime
{
    public const string EngineVariable = "BUILDINGHUB_TEST_DATABASE";

    private readonly IDatabaseContainer _container;

    public DatabaseFixture()
    {
        var engine = Environment.GetEnvironmentVariable(EngineVariable);
        Provider = string.IsNullOrEmpty(engine)
            ? DatabaseProvider.PostgreSql
            : Enum.Parse<DatabaseProvider>(engine, ignoreCase: true);
        _container = Provider switch
        {
            // Each test class runs its own app host with its own connection pool against this one server, in
            // parallel, so the default limit of 100 connections is too low.
            DatabaseProvider.PostgreSql => new PostgreSqlBuilder("postgres:17-alpine")
                .WithCommand("-c", "max_connections=400")
                .Build(),
            DatabaseProvider.SqlServer => new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build(),
            _ => throw new InvalidOperationException($"Unknown {EngineVariable}: {engine}"),
        };
    }

    public DatabaseProvider Provider { get; }

    public bool OnSqlServer => Provider == DatabaseProvider.SqlServer;

    public async ValueTask InitializeAsync() => await _container.StartAsync();

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();

    /// <summary>Creates an empty database with a unique name and returns its connection string.</summary>
    public async Task<string> CreateDatabaseAsync()
    {
        var name = "Test" + Guid.NewGuid().ToString("N");
        if (OnSqlServer)
        {
            await using var connection = new SqlConnection(_container.GetConnectionString());
            await connection.OpenAsync();
            await using var command = new SqlCommand($"CREATE DATABASE \"{name}\"", connection);
            await command.ExecuteNonQueryAsync();
            return new SqlConnectionStringBuilder(_container.GetConnectionString()) { InitialCatalog = name }.ConnectionString;
        }
        else
        {
            await using var connection = new NpgsqlConnection(_container.GetConnectionString());
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", connection);
            await command.ExecuteNonQueryAsync();
            return new NpgsqlConnectionStringBuilder(_container.GetConnectionString()) { Database = name }.ConnectionString;
        }
    }

    /// <summary>Database options for a test that works on the database without the app.</summary>
    public DbContextOptions<BuildingHubDbContext> Options(string connectionString) =>
        new DbContextOptionsBuilder<BuildingHubDbContext>().UseBuildingHubDatabase(connectionString, Provider).Options;

    /// <summary>Creates a database with every migration applied.</summary>
    public async Task<string> CreateMigratedDatabaseAsync()
    {
        var connectionString = await CreateDatabaseAsync();
        await using var db = new BuildingHubDbContext(Options(connectionString));
        await db.Database.MigrateAsync();
        return connectionString;
    }

    /// <summary>The settings that point the app at a database on this server.</summary>
    public Dictionary<string, string?> Settings() => new() { [DatabaseOptions.ProviderKey] = Provider.ToString() };
}
