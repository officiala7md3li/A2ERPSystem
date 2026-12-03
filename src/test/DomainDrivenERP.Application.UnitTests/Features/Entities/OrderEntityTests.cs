using DomainDrivenERP.Domain.Entities.Orders;
using DomainDrivenERP.Domain.Entities.Orders.DomainEvents;
using DomainDrivenERP.Domain.Errors;
using FluentAssertions;

namespace DomainDrivenERP.Application.UnitTests.Features.Entities;

public class OrderEntityTests
{
    [Fact]
    public void Order_Create_And_AddLineItem_DoesNotThrowNullReferenceException()
    {
        var orderResult = Order.Create(Guid.NewGuid());
        orderResult.IsSuccess.Should().BeTrue();
        Order order = orderResult.Value;

        var productId = Guid.NewGuid();
        var addResult = order.AddLineItem(productId, 250m, 3);

        addResult.IsSuccess.Should().BeTrue();
        order.LineItems.Should().ContainSingle();
        var addedItem = order.LineItems.Single();
        addedItem.ProductId.Should().Be(productId);
        addedItem.Quantity.Should().Be(3);
        addedItem.UnitPrice.Amount.Should().Be(250m);

        order.GetDomainEvents().OfType<AddLineItemDomainEvent>().Should().ContainSingle();
    }

    [Fact]
    public void Order_RemoveLineItem_WhenLineItemDoesNotExist_ReturnsLineItemNotFound()
    {
        var order = Order.Create(Guid.NewGuid()).Value;

        var result = order.RemoveLineItem(Guid.NewGuid());

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(DomainErrors.OrderErrors.LineItemNotFound);
    }
}
