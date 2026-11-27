using Piston.Domain.Common;

namespace Piston.Domain.Audit;

/// <summary>An append-only line "who did what to which record". Never updated or deleted.</summary>
public sealed class AuditEvent : Entity
{
    private AuditEvent()
    {
        EntityType = null!;
        Action = null!;
    }

    public AuditEvent(Guid? userId, Guid? vehicleId, string entityType, Guid entityId, string action, DateTimeOffset at)
    {
        UserId = userId;
        VehicleId = vehicleId;
        EntityType = Guard.Required(entityType, "Entity type", 60);
        EntityId = entityId;
        Action = Guard.Required(action, "Action", 60);
        CreatedAt = at;
        UpdatedAt = at;
    }

    public Guid? UserId { get; private set; }

    public Guid? VehicleId { get; private set; }

    public string EntityType { get; private set; }

    public Guid EntityId { get; private set; }

    public string Action { get; private set; }
}
