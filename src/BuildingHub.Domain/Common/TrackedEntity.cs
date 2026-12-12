namespace BuildingHub.Domain.Common;

/// <summary>A mutable record with an identity and change metadata (DATA-01, DATA-02). The persistence layer fills in
/// the metadata when it saves; the domain never sets it.</summary>
public abstract class TrackedEntity
{
    public long Id { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public long? CreatedBy { get; private set; }

    public DateTimeOffset? ModifiedAt { get; private set; }

    public long? ModifiedBy { get; private set; }
}
