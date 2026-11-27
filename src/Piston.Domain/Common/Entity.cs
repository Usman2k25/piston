namespace Piston.Domain.Common;

/// <summary>
/// Base class for every stored entity. Ids are generated in C# (UUID v7 = time-ordered,
/// so new rows land at the end of the primary-key index instead of random positions).
/// </summary>
public abstract class Entity
{
    protected Entity()
    {
        Id = Guid.CreateVersion7();
        CreatedAt = DateTimeOffset.UtcNow;
        UpdatedAt = CreatedAt;
    }

    public Guid Id { get; protected set; }

    public DateTimeOffset CreatedAt { get; protected set; }

    public DateTimeOffset UpdatedAt { get; protected set; }

    /// <summary>Call from any method that changes the entity.</summary>
    protected void Touch(DateTimeOffset now) => UpdatedAt = now;
}
