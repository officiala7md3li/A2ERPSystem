using DomainDrivenERP.Application.Features.Products.Commands.AddProduct;
using DomainDrivenERP.Domain.Abstractions.Persistence.Data;
using DomainDrivenERP.Domain.Abstractions.Persistence.Repositories;
using DomainDrivenERP.Domain.Entities.Categories;
using DomainDrivenERP.Domain.Entities.Products;
using DomainDrivenERP.Domain.Entities.UnitOfMeasures;
using FluentAssertions;
using Moq;

namespace DomainDrivenERP.Application.UnitTests.Features.Products.Commands.AddProduct;

public class AddProductCommandHandlerTests
{
    private readonly Mock<IProductRepository> _productRepoMock = new();
    private readonly Mock<ICategoryRepository> _categoryRepoMock = new();
    private readonly Mock<IUnitOfMeasureRepository> _uomRepoMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();

    private AddProductCommandHandler CreateHandler()
        => new(
            _productRepoMock.Object,
            _categoryRepoMock.Object,
            _uomRepoMock.Object,
            _unitOfWorkMock.Object);

    private static AddProductCommand CreateValidCommand(Guid? categoryId = null, Guid? uomId = null)
        => new(
            CategoryId: categoryId ?? Guid.NewGuid(),
            ProductId: Guid.NewGuid(),
            ProductName: "Wireless Mouse",
            Amount: 250m,
            Currency: "EGP",
            StockQuantity: 15,
            SKU: "SKU00001",
            Model: "WM-100",
            Details: "Ergonomic wireless mouse",
            UnitOfMeasureId: uomId ?? Guid.NewGuid());

    [Fact]
    public void Validator_WhenUnitOfMeasureIdIsEmpty_FailsValidation()
    {
        var validator = new AddProductCommandValidator();
        var command = CreateValidCommand(uomId: Guid.Empty);

        var validationResult = validator.Validate(command);

        validationResult.IsValid.Should().BeFalse();
        validationResult.Errors.Should().Contain(e => e.PropertyName == nameof(AddProductCommand.UnitOfMeasureId));
    }

    [Fact]
    public void Validator_WhenCommandIsValid_PassesValidation()
    {
        var validator = new AddProductCommandValidator();
        var command = CreateValidCommand();

        var validationResult = validator.Validate(command);

        validationResult.IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task Handle_WhenUnitOfMeasureNotFound_ReturnsFailureAndDoesNotPersist()
    {
        var category = Category.Create("Electronics").Value;
        var command = CreateValidCommand(categoryId: category.Id);

        _categoryRepoMock
            .Setup(r => r.GetByIdAsync(command.CategoryId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(category);
        _uomRepoMock
            .Setup(r => r.GetByIdAsync(command.UnitOfMeasureId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((UnitOfMeasure?)null);

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Message.Should().Contain("Unit of measure not found");
        _productRepoMock.Verify(r => r.AddAsync(It.IsAny<Product>(), It.IsAny<CancellationToken>()), Times.Never);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_OnEmptyProductRepositoryWithValidUom_Succeeds()
    {
        var category = Category.Create("Electronics").Value;
        var uom = UnitOfMeasure.Create("PCS", "Piece", "قطعة", UomType.Quantity).Value;
        var command = CreateValidCommand(categoryId: category.Id, uomId: uom.Id);

        _categoryRepoMock
            .Setup(r => r.GetByIdAsync(command.CategoryId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(category);
        _uomRepoMock
            .Setup(r => r.GetByIdAsync(command.UnitOfMeasureId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(uom);
        _productRepoMock
            .Setup(r => r.GetByNameAsync(command.ProductName, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Product?)null);

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Name.Should().Be(command.ProductName);
        result.Value.UnitOfMeasureId.Should().Be(uom.Id);
        _productRepoMock.Verify(r => r.AddAsync(It.Is<Product>(p => p.UnitOfMeasureId == uom.Id), It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenProductWithSameNameExists_ReturnsDuplicateFailure()
    {
        var category = Category.Create("Electronics").Value;
        var uom = UnitOfMeasure.Create("PCS", "Piece", "قطعة", UomType.Quantity).Value;
        var existingProduct = Product.Create(
            "Wireless Mouse", 250m, "EGP", 5, "SKU00001", "WM-100", "Details", category.Id, uom.Id).Value;
        var command = CreateValidCommand(categoryId: category.Id, uomId: uom.Id);

        _categoryRepoMock
            .Setup(r => r.GetByIdAsync(command.CategoryId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(category);
        _uomRepoMock
            .Setup(r => r.GetByIdAsync(command.UnitOfMeasureId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(uom);
        _productRepoMock
            .Setup(r => r.GetByNameAsync(command.ProductName, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingProduct);

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Message.Should().Contain("already exists");
        _productRepoMock.Verify(r => r.AddAsync(It.IsAny<Product>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
