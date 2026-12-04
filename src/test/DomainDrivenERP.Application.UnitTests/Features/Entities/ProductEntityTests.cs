using DomainDrivenERP.Domain.Entities.Products;
using DomainDrivenERP.Domain.Errors;
using FluentAssertions;

namespace DomainDrivenERP.Application.UnitTests.Features.Entities;

public class ProductEntityTests
{
    [Fact]
    public void Product_Create_WithEmptyUnitOfMeasureId_ReturnsInvalidUnitOfMeasureId()
    {
        var result = Product.Create(
            name: "Laptop",
            amount: 1500m,
            currency: "EGP",
            stockQuantity: 10,
            sku: "SKU00001",
            model: "Pro-15",
            details: "Business laptop",
            categoryId: Guid.NewGuid(),
            unitOfMeasureId: Guid.Empty);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(DomainErrors.ProductErrors.InvalidUnitOfMeasureId);
    }

    [Fact]
    public void Product_Create_WithValidUnitOfMeasureId_SucceedsAndSetsProperty()
    {
        var uomId = Guid.NewGuid();

        var result = Product.Create(
            name: "Laptop",
            amount: 1500m,
            currency: "EGP",
            stockQuantity: 10,
            sku: "SKU00001",
            model: "Pro-15",
            details: "Business laptop",
            categoryId: Guid.NewGuid(),
            unitOfMeasureId: uomId);

        result.IsSuccess.Should().BeTrue();
        result.Value.UnitOfMeasureId.Should().Be(uomId);
    }

    [Fact]
    public void Product_SetUnitOfMeasure_WithEmptyGuid_ReturnsFailureAndPreservesExisting()
    {
        var originalUomId = Guid.NewGuid();
        var product = Product.Create(
            "Laptop", 1500m, "EGP", 10, "SKU00001", "Pro-15", "Details", Guid.NewGuid(), originalUomId).Value;

        var result = product.SetUnitOfMeasure(Guid.Empty);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(DomainErrors.ProductErrors.InvalidUnitOfMeasureId);
        product.UnitOfMeasureId.Should().Be(originalUomId);
    }

    [Fact]
    public void Product_SetUnitOfMeasure_WithValidGuid_UpdatesUnitOfMeasureId()
    {
        var originalUomId = Guid.NewGuid();
        var updatedUomId = Guid.NewGuid();
        var product = Product.Create(
            "Laptop", 1500m, "EGP", 10, "SKU00001", "Pro-15", "Details", Guid.NewGuid(), originalUomId).Value;

        var result = product.SetUnitOfMeasure(updatedUomId);

        result.IsSuccess.Should().BeTrue();
        product.UnitOfMeasureId.Should().Be(updatedUomId);
    }
}
