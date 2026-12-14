namespace BuildingHub.Domain.Common;

/// <summary>A record that belongs to one building (ADR 0020). The persistence layer sets <see cref="TenantId"/> from
/// the building of the current request when the record is added, and refuses a record of another building; the
/// domain never sets it.</summary>
public interface ITenantOwned
{
    long TenantId { get; }
}
