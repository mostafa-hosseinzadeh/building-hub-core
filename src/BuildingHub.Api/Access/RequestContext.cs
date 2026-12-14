using System.Security.Claims;
using BuildingHub.Api.Hosting;
using BuildingHub.Application.Common;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.Audit;

namespace BuildingHub.Api.Access;

/// <summary>Marks the roles an endpoint is used as, in order of preference, for the acting role of audit events.</summary>
internal sealed record ActingRolesMetadata(IReadOnlyList<Role> Roles);

internal sealed class RequestContext(IHttpContextAccessor accessor) : IRequestContext
{
    public long? UserId =>
        long.TryParse(accessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    public Role? ActingRole
    {
        get
        {
            var context = accessor.HttpContext;
            var roles = context?.GetEndpoint()?.Metadata.GetMetadata<ActingRolesMetadata>()?.Roles ?? [];
            foreach (var role in roles)
            {
                if (context!.User.IsInRole(role.ToString()))
                {
                    return role;
                }
            }

            return null;
        }
    }

    /// <summary>The web, or the system for server commands, which run without a request.</summary>
    public AuditChannel Channel => accessor.HttpContext is null ? AuditChannel.System : AuditChannel.Web;

    public IReadOnlySet<Role> Roles =>
        accessor.HttpContext?.User.FindAll(ClaimTypes.Role)
            .Select(c => Enum.TryParse<Role>(c.Value, out var role) ? role : (Role?)null)
            .OfType<Role>()
            .ToHashSet() ?? [];

    public string CorrelationId => accessor.HttpContext is { } context ? CorrelationIdMiddleware.Get(context) : "";
}
