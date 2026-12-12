using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BuildingHub.Integration.Tests.Access;

/// <summary>The audit log is append-only and hash-chained (docs/security/README.md).</summary>
public sealed class AuditChainTests(PostgresFixture postgres) : IAsyncLifetime
{
    private AppHost _host = null!;

    public async ValueTask InitializeAsync()
    {
        _host = await AppHost.StartAsync(postgres);
        await SetupData.RunAsync(_host);
        using var client = _host.CreateClient();
        await client.PostAsync("access/session/login", new Contracts.Access.LoginRequest("manager", "wrong-password"));
        await client.LoginAsync("manager", SetupData.ManagerPassword);
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task Every_event_links_to_the_one_before_it()
    {
        var events = await _host.WithDbAsync(db => db.AuditEvents.AsNoTracking().OrderBy(e => e.Id).ToListAsync());

        Assert.True(events.Count >= 3);
        Assert.Null(events[0].PreviousHash);
        string? previous = null;
        foreach (var audit in events)
        {
            Assert.True(audit.Verify(previous), $"event {audit.Id} ({audit.Action}) does not verify");
            previous = audit.Hash;
        }
    }

    [Theory]
    [InlineData("""UPDATE "Audit"."AuditEvent" SET "Action" = 'tampered'""")]
    [InlineData("""DELETE FROM "Audit"."AuditEvent" """)]
    [InlineData("""TRUNCATE "Audit"."AuditEvent" """)]
    public async Task The_database_refuses_changes_to_audit_events(string sql)
    {
        var error = await Assert.ThrowsAsync<PostgresException>(() =>
            _host.WithDbAsync(db => db.Database.ExecuteSqlRawAsync(sql, TestContext.Current.CancellationToken)));

        Assert.Equal(PostgresErrorCodes.RestrictViolation, error.SqlState);
    }

    [Fact]
    public async Task A_changed_event_no_longer_verifies()
    {
        var first = await _host.WithDbAsync(db => db.AuditEvents.AsNoTracking().OrderBy(e => e.Id).FirstAsync());
        var tampered = typeof(Domain.Audit.AuditEvent).GetProperty(nameof(first.Action))!;
        tampered.SetValue(first, "access.something_else");

        Assert.False(first.Verify(null));
    }
}
