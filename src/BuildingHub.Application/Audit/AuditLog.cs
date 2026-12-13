using System.Text.Json;
using BuildingHub.Application.Common;
using BuildingHub.Domain.Audit;

namespace BuildingHub.Application.Audit;

/// <summary>Adds audit events to the current unit of work; they are saved and chained with it.</summary>
public sealed class AuditLog(IAppDb db, IRequestContext request, TimeProvider clock)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Adds an event. <c>changes</c> is serialized as JSON: leave personal data out or masked. <c>userId</c>
    /// names the user when it is not the signed-in one (login events).</summary>
    public void Record(string action, string entityType, object? entityId, object? changes = null, long? userId = null)
    {
        db.AuditEvents.Add(AuditEvent.Record(
            clock.GetUtcNow(),
            userId ?? request.UserId,
            request.ActingRole?.ToString(),
            request.Channel,
            action,
            entityType,
            entityId?.ToString(),
            changes is null ? null : JsonSerializer.Serialize(changes, Json),
            request.CorrelationId));
    }
}
