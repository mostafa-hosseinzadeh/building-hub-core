using BuildingHub.Domain.Common;

namespace BuildingHub.Domain.Access;

/// <summary>The period one manager is active in a building. Exactly one term per building is open at a time (R-0004
/// FR-2); the database enforces it with a partial unique index. The first term starts with the building; later ones
/// only through a handover.</summary>
public sealed class ManagementTerm : TrackedEntity, ITenantOwned
{
    /// <inheritdoc/>
    public long TenantId { get; private set; }

    private ManagementTerm()
    {
    }

    public long UserId { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    public DateTimeOffset? EndedAt { get; private set; }

    /// <summary>The handover that ended the term (milestone 6).</summary>
    public long? HandoverId { get; private set; }

    public bool IsOpen => EndedAt is null;

    /// <summary>A merge of verified persons moved the term to the surviving account (ADR 0021 point 9).</summary>
    public void MoveToUser(long userId) => UserId = userId;

    public static ManagementTerm StartFirst(long userId, DateTimeOffset startedAt) =>
        new() { UserId = userId, StartedAt = startedAt };
}
