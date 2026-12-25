using BuildingHub.Domain.Access;
using BuildingHub.Domain.Audit;

namespace BuildingHub.Application.Common;

/// <summary>Who is making the current request, and as which role (R-0004 FR-7).</summary>
public interface IRequestContext
{
    long? UserId { get; }

    /// <summary>The role the endpoint is used as: the first of the endpoint's roles that the user holds.</summary>
    Role? ActingRole { get; }

    /// <summary>Where the request came from; every HTTP request of the site is <see cref="AuditChannel.Web"/>.</summary>
    AuditChannel Channel { get; }

    /// <summary>The roles the signed-in user holds now, from the session (refreshed every minute).</summary>
    IReadOnlySet<Role> Roles { get; }

    /// <summary>The session of the browser, the same from sign-in to sign-out; null outside one (the bot, a job).</summary>
    Guid? SessionId { get; }

    string CorrelationId { get; }
}
