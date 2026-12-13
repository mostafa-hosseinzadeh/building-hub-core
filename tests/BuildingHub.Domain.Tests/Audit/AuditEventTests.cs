using System.Security.Cryptography;
using System.Text;
using BuildingHub.Domain.Audit;

namespace BuildingHub.Domain.Tests.Audit;

/// <summary>The C# side of the hash chain; the integration tests check it against the database trigger.</summary>
public sealed class AuditEventTests
{
    [Fact]
    public void The_moment_is_kept_in_utc_to_the_microsecond()
    {
        var local = new DateTimeOffset(2026, 6, 1, 12, 0, 0, TimeSpan.FromHours(3.5)).AddTicks(1234567);

        var audit = AuditEvent.Record(local, 1, "Manager", AuditChannel.Web, "test.action", "Thing", "5", null, "corr-12345678");

        Assert.Equal(TimeSpan.Zero, audit.OccurredAt.Offset);
        Assert.Equal(local.UtcTicks - 7, audit.OccurredAt.UtcTicks);
    }

    [Fact]
    public void The_hash_covers_the_previous_hash_and_every_field_in_a_fixed_format()
    {
        // The database trigger computes the same text; changing the formula breaks every stored chain.
        var audit = AuditEvent.Record(DateTimeOffset.UnixEpoch.AddTicks(10), 7, "Manager", AuditChannel.Telegram, "a.b", "Thing", "5", """{"x":1}""", "corr");
        const string Text = "prev\u001f1970-01-01T00:00:00.000001Z\u001f7\u001fManager\u001fTelegram\u001fa.b\u001fThing\u001f5\u001f{\"x\":1}\u001fcorr";
        Stored(audit, "prev", Sha256(Text));

        Assert.True(audit.Verify("prev"));
        Assert.False(audit.Verify(null));
        Assert.False(audit.Verify("other"));
    }

    [Fact]
    public void Missing_values_are_empty_fields()
    {
        var audit = AuditEvent.Record(DateTimeOffset.UnixEpoch, null, null, AuditChannel.Web, "a", "b", null, null, "c");
        Stored(audit, null, Sha256("\u001f1970-01-01T00:00:00.000000Z\u001f\u001f\u001fWeb\u001fa\u001fb\u001f\u001f\u001fc"));

        Assert.True(audit.Verify(null));
    }

    [Fact]
    public void A_changed_field_fails_verification()
    {
        var audit = AuditEvent.Record(DateTimeOffset.UnixEpoch, null, null, AuditChannel.Web, "a", "b", null, null, "c");
        Stored(audit, null, Sha256("\u001f1970-01-01T00:00:00.000000Z\u001f\u001f\u001fWeb\u001fa\u001fb\u001f\u001f\u001fc"));

        typeof(AuditEvent).GetProperty(nameof(AuditEvent.EntityType))!.SetValue(audit, "x");

        Assert.False(audit.Verify(null));
    }

    private static void Stored(AuditEvent audit, string? previousHash, string hash)
    {
        typeof(AuditEvent).GetProperty(nameof(AuditEvent.PreviousHash))!.SetValue(audit, previousHash);
        typeof(AuditEvent).GetProperty(nameof(AuditEvent.Hash))!.SetValue(audit, hash);
    }

    private static string Sha256(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
