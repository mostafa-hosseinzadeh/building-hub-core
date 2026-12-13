using BuildingHub.Infrastructure.Persistence;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(PostgresFixture))]

namespace BuildingHub.Integration.Tests.Infrastructure;

/// <summary>
/// One disposable PostgreSQL 17 server (the host's major version) for the test run, started by Testcontainers (Docker required).
/// Each test class creates its own database on it, so classes never share data (TEST-27).
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    // Each test class runs its own app host with its own connection pool against this one server, in parallel, so
    // the default limit of 100 connections is too low.
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17-alpine")
        .WithCommand("-c", "max_connections=400")
        .Build();

    public async ValueTask InitializeAsync() => await _container.StartAsync();

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();

    /// <summary>Creates an empty database with a unique name and returns its connection string.</summary>
    public async Task<string> CreateDatabaseAsync()
    {
        var name = "Test" + Guid.NewGuid().ToString("N");
        await using var connection = new NpgsqlConnection(_container.GetConnectionString());
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", connection);
        await command.ExecuteNonQueryAsync();
        return new NpgsqlConnectionStringBuilder(_container.GetConnectionString()) { Database = name }.ConnectionString;
    }

    /// <summary>Creates a database with every migration applied.</summary>
    public async Task<string> CreateMigratedDatabaseAsync()
    {
        var connectionString = await CreateDatabaseAsync();
        await using var db = new BuildingHubDbContext(
            new DbContextOptionsBuilder<BuildingHubDbContext>().UseBuildingHubDatabase(connectionString).Options);
        await db.Database.MigrateAsync();
        return connectionString;
    }
}
