using Piston.Domain.Common;

namespace Piston.Domain.Tests.Common;

public class EntityTests
{
    private sealed class TestEntity : Entity;

    [Fact]
    public void New_entity_gets_a_non_empty_id()
    {
        var entity = new TestEntity();

        Assert.NotEqual(Guid.Empty, entity.Id);
    }

    [Fact]
    public void Two_entities_never_share_an_id()
    {
        var first = new TestEntity();
        var second = new TestEntity();

        Assert.NotEqual(first.Id, second.Id);
    }

    [Fact]
    public void New_entity_starts_with_UpdatedAt_equal_to_CreatedAt()
    {
        var entity = new TestEntity();

        Assert.Equal(entity.CreatedAt, entity.UpdatedAt);
        Assert.Equal(TimeSpan.Zero, entity.CreatedAt.Offset);
    }
}
