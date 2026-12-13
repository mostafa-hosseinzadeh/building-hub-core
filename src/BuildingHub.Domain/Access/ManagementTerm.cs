using BuildingHub.Domain.Common;

namespace BuildingHub.Domain.Access;

/// <summary>The period one manager is active. Exactly one term is open at a time (R-0004 FR-2); the database enforces
/// it with a partial unique index. The first term starts at setup; later ones only through a handover.</summary>
public sealed class ManagementTerm : TrackedEntity
{
    private ManagementTerm()
    {
    }

    public long UserId { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    public DateTimeOffset? EndedAt { get; private set; }

    /// <summary>The handover that ended the term (milestone 6).</summary>
    public long? HandoverId { get; private set; }

    public bool IsOpen => EndedAt is null;

    public static ManagementTerm StartFirst(long userId, DateTimeOffset startedAt) =>
        new() { UserId = userId, StartedAt = startedAt };
}
