using BuildingHub.Domain.Access;

namespace BuildingHub.Application.Common;

/// <summary>Who is making the current request, and as which role (R-0004 FR-7).</summary>
public interface IRequestContext
{
    long? UserId { get; }

    /// <summary>The role the endpoint is used as: the first of the endpoint's roles that the user holds.</summary>
    Role? ActingRole { get; }

    string CorrelationId { get; }
}
