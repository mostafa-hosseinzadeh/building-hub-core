using System.Text.Json.Serialization;

namespace BuildingHub.Contracts.Access;

/// <summary>The roles of R-0004. Administrator and auditor are assigned; the manager roles come from management terms
/// and handovers; owner and resident come only from tenures.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Role>))]
public enum Role
{
    Administrator,
    Manager,
    IncomingManager,
    PastManager,
    Auditor,
    Owner,
    Resident,
}
