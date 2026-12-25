using System.Security.Claims;
using BuildingHub.Api.Hosting;
using BuildingHub.Application.Common;
using BuildingHub.Application.Messaging;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.Audit;
using Microsoft.AspNetCore.Authentication;

namespace BuildingHub.Api.Access;

/// <summary>Marks the roles an endpoint is used as, in order of preference, for the acting role of audit events.</summary>
internal sealed record ActingRolesMetadata(IReadOnlyList<Role> Roles);

/// <summary>The HTTP user, or during a bot update the verified person behind the messenger user (<see cref="BotActor"/>).</summary>
internal sealed class RequestContext(IHttpContextAccessor accessor, BotActor bot) : IRequestContext
{
    private const string SessionKey = "BuildingHub.SessionId";

    /// <summary>Keeps the id of the session cookie for the request; the principal changes on the way (building roles).</summary>
    public static void SetSession(HttpContext context, AuthenticationProperties properties) =>
        context.Items[SessionKey] = SessionIdOf(properties);

    public static Guid? SessionIdOf(AuthenticationProperties? properties) =>
        properties?.Items.TryGetValue(AccessSetup.SessionIdItem, out var text) == true && Guid.TryParse(text, out var id) ? id : null;

    public long? UserId => bot.Active
        ? bot.UserId
        : long.TryParse(accessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    public Role? ActingRole
    {
        get
        {
            if (bot.Active)
            {
                return null;
            }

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
    public AuditChannel Channel => bot.Active ? bot.Channel : accessor.HttpContext is null ? AuditChannel.System : AuditChannel.Web;

    public IReadOnlySet<Role> Roles => bot.Active
        ? new HashSet<Role>()
        : accessor.HttpContext?.User.FindAll(ClaimTypes.Role)
            .Select(c => Enum.TryParse<Role>(c.Value, out var role) ? role : (Role?)null)
            .OfType<Role>()
            .ToHashSet() ?? [];

    public Guid? SessionId => bot.Active ? null : accessor.HttpContext?.Items[SessionKey] as Guid?;

    public string CorrelationId => accessor.HttpContext is { } context ? CorrelationIdMiddleware.Get(context) : "";
}
