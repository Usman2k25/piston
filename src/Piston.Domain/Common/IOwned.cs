namespace Piston.Domain.Common;

/// <summary>Marks data that belongs to one owner. Repositories always filter by <see cref="OwnerId"/>.</summary>
public interface IOwned
{
    Guid OwnerId { get; }
}
