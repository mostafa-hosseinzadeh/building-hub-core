using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace BuildingHub.Domain.Audit;

/// <summary>Where an action came from (R-0021: bot actions are audited with their channel).</summary>
public enum AuditChannel
{
    Web,
    Telegram,
    Bale,

    /// <summary>Background jobs and migrations, without a user.</summary>
    System,
}

/// <summary>
/// One append-only audit record (docs/security/README.md). Events form one hash chain per building and one for the
/// platform: each hash covers the event's fields and the previous hash in the same chain, so a changed or removed row breaks every later hash. A database trigger
/// assigns the identity, <see cref="PreviousHash"/> and <see cref="Hash"/> under a lock, so the chain follows the
/// order of <see cref="Id"/> whoever inserts; it rejects updates and deletes. <see cref="Verify"/> recomputes the
/// same hash for the nightly check (milestone 7). Keep both formulas identical.
/// </summary>
public sealed class AuditEvent
{
    private AuditEvent()
    {
        Action = "";
        EntityType = "";
        CorrelationId = "";
    }

    public long Id { get; private set; }

    /// <summary>The building whose chain the event belongs to, or null for the platform chain (ADR 0020). Set by the
    /// persistence layer from the current building. Not covered by the hash, so a building's chain still verifies
    /// after a restore into a new tenant (ADR 0022).</summary>
    public long? TenantId { get; private set; }

    /// <summary>When it happened, UTC, to the microsecond (the database precision, so the hash survives a round trip).</summary>
    public DateTimeOffset OccurredAt { get; private set; }

    /// <summary>Null for anonymous actions such as a failed login for an unknown name or the setup wizard.</summary>
    public long? UserId { get; private set; }

    /// <summary>The role the user acted as (R-0004 FR-7), or null when no role applies.</summary>
    public string? ActingRole { get; private set; }

    public AuditChannel Channel { get; private set; }

    /// <summary>A stable dotted name such as <c>access.login_failed</c>.</summary>
    public string Action { get; private set; }

    public string EntityType { get; private set; }

    public string? EntityId { get; private set; }

    /// <summary>JSON describing what changed, with personal data masked where it is not needed.</summary>
    public string? Changes { get; private set; }

    public string CorrelationId { get; private set; }

    public string? PreviousHash { get; private set; }

    /// <summary>Lower-case hex SHA-256, set by the database on insert (null on an unsaved event).</summary>
    public string Hash { get; private set; } = null!;

    public static AuditEvent Record(
        DateTimeOffset occurredAt,
        long? userId,
        string? actingRole,
        AuditChannel channel,
        string action,
        string entityType,
        string? entityId,
        string? changes,
        string correlationId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(action);
        ArgumentException.ThrowIfNullOrWhiteSpace(entityType);
        var utc = occurredAt.ToUniversalTime();
        return new AuditEvent
        {
            OccurredAt = utc.AddTicks(-(utc.Ticks % 10)),
            UserId = userId,
            ActingRole = actingRole,
            Channel = channel,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            Changes = changes,
            CorrelationId = correlationId ?? "",
        };
    }

    /// <summary>True when the stored hash matches the fields and <paramref name="previousHash"/> (the prior event's hash).</summary>
    public bool Verify(string? previousHash) =>
        PreviousHash == previousHash && string.Equals(Hash, ComputeHash(), StringComparison.Ordinal);

    private string ComputeHash()
    {
        // Unit separators between fields; a missing value is written as an empty field.
        const char Separator = '\u001f';
        var text = string.Join(
            Separator,
            PreviousHash ?? "",
            OccurredAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", CultureInfo.InvariantCulture),
            UserId?.ToString(CultureInfo.InvariantCulture) ?? "",
            ActingRole ?? "",
            Channel.ToString(),
            Action,
            EntityType,
            EntityId ?? "",
            Changes ?? "",
            CorrelationId);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }
}
