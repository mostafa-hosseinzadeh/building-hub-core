using System.Data.Common;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Integration.Tests.Access;

/// <summary>The audit log is append-only and hash-chained, one chain per building and one for the platform
/// (docs/security/README.md; ADR 0020).</summary>
public sealed class AuditChainTests(DatabaseFixture database) : IAsyncLifetime
{
    private AppHost _host = null!;

    public async ValueTask InitializeAsync()
    {
        _host = await AppHost.StartAsync(database);
        await SetupData.RunAsync(_host);
        using var client = _host.CreateClient();
        await client.PostAsync("access/session/login", new Contracts.Access.LoginRequest("manager", "wrong-password"));
        await client.LoginAsync("manager", SetupData.ManagerPassword);
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    [Trait("AC", "R-0023.AC-4")]
    public async Task Every_event_links_to_the_one_before_it_in_its_own_chain()
    {
        var events = await _host.WithDbAsync(db => db.AuditEvents.IgnoreQueryFilters().AsNoTracking().OrderBy(e => e.Id).ToListAsync());

        // Setup writes to the building's chain, sign-in to the platform's (ADR 0020).
        var chains = events.GroupBy(e => e.TenantId).ToList();
        Assert.Equal(2, chains.Count);
        foreach (var chain in chains)
        {
            Assert.Null(chain.First().PreviousHash);
            string? previous = null;
            foreach (var audit in chain)
            {
                Assert.True(audit.Verify(previous), $"event {audit.Id} ({audit.Action}) does not verify in chain {chain.Key}");
                previous = audit.Hash;
            }
        }
    }

    [Fact]
    public async Task Events_saved_together_with_Persian_text_chain_in_id_order()
    {
        // Non-ASCII text checks the UTF-8 encoding of the hashed text; a moment with microseconds and an offset
        // checks the UTC format; several rows in one save check the order within one statement.
        var moment = new DateTimeOffset(2025, 3, 21, 11, 30, 15, TimeSpan.FromHours(3.5)).AddTicks(1_234_560);
        await _host.WithDbAsync(async db =>
        {
            for (var i = 0; i < 3; i++)
            {
                db.AuditEvents.Add(Domain.Audit.AuditEvent.Record(
                    moment.AddSeconds(i), null, "مدیر", Domain.Audit.AuditChannel.Web, "test.persian", "نمونه", $"{i}",
                    $$"""{"نام":"ساختمان نمونه {{i}}"}""", "correlation-" + i));
            }

            return await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        });

        var events = await _host.WithDbAsync(db => db.AuditEvents.AsNoTracking().OrderBy(e => e.Id).ToListAsync());
        // The engine may number rows of one statement in any order; the chain follows the numbers.
        Assert.Equal(["0", "1", "2"], events.Where(e => e.Action == "test.persian").Select(e => e.EntityId).Order());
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
    [InlineData("""TRUNCATE TABLE "Audit"."AuditEvent" """)]
    public async Task The_database_refuses_changes_to_audit_events(string sql)
    {
        var error = await Assert.ThrowsAnyAsync<DbException>(() =>
            _host.WithDbAsync(db => db.Database.ExecuteSqlRawAsync(sql, TestContext.Current.CancellationToken)));

        DatabaseErrors.AssertAppendOnly(error);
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
