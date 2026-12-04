using DomainDrivenERP.Domain.Primitives;
using FluentAssertions;

namespace DomainDrivenERP.Application.UnitTests.Features.Entities;

public class BaseEntityEqualityTests
{
    private sealed class TestEntity : BaseEntity
    {
        public TestEntity(Guid id) : base(id) { }
    }

    private sealed class OtherTestEntity : BaseEntity
    {
        public OtherTestEntity(Guid id) : base(id) { }
    }

    [Fact]
    public void OperatorEqualsAndNotEquals_WhenBothNull_ReturnsExpectedResults()
    {
        BaseEntity? left = null;
        BaseEntity? right = null;

        (left == right).Should().BeTrue();
        (left != right).Should().BeFalse();
    }

    [Fact]
    public void OperatorEqualsAndNotEquals_WhenOneSideIsNull_ReturnsExpectedResults()
    {
        BaseEntity? entity = new TestEntity(Guid.NewGuid());
        BaseEntity? nullEntity = null;

        (entity == nullEntity).Should().BeFalse();
        (nullEntity == entity).Should().BeFalse();
        (entity != nullEntity).Should().BeTrue();
        (nullEntity != entity).Should().BeTrue();
    }

    [Fact]
    public void OperatorEqualsAndNotEquals_SameTypeAndSameId_ReturnsTrue()
    {
        var id = Guid.NewGuid();
        BaseEntity first = new TestEntity(id);
        BaseEntity second = new TestEntity(id);

        (first == second).Should().BeTrue();
        (first != second).Should().BeFalse();
    }

    [Fact]
    public void OperatorEqualsAndNotEquals_SameTypeAndDifferentId_ReturnsFalse()
    {
        BaseEntity first = new TestEntity(Guid.NewGuid());
        BaseEntity second = new TestEntity(Guid.NewGuid());

        (first == second).Should().BeFalse();
        (first != second).Should().BeTrue();
    }

    [Fact]
    public void OperatorEqualsAndNotEquals_DifferentTypesWithSameId_ReturnsFalse()
    {
        var id = Guid.NewGuid();
        BaseEntity first = new TestEntity(id);
        BaseEntity second = new OtherTestEntity(id);

        (first == second).Should().BeFalse();
        (first != second).Should().BeTrue();
    }
}
