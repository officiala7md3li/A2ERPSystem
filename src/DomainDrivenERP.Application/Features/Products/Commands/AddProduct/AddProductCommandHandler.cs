using DomainDrivenERP.Application.Abstractions.Messaging;
using DomainDrivenERP.Domain.Abstractions.Persistence.Data;
using DomainDrivenERP.Domain.Abstractions.Persistence.Repositories;
using DomainDrivenERP.Domain.Entities.Products;
using DomainDrivenERP.Domain.Entities.UnitOfMeasures;
using DomainDrivenERP.Domain.Shared.Results;
using System.Threading;
using System.Threading.Tasks;

namespace DomainDrivenERP.Application.Features.Products.Commands.AddProduct;

public class AddProductCommandHandler : ICommandHandler<AddProductCommand, Product>
{
    private readonly IProductRepository _productRepository;
    private readonly ICategoryRepository _categoryRepository;
    private readonly IUnitOfMeasureRepository _unitOfMeasureRepository;
    private readonly IUnitOfWork _unitOfWork;

    public AddProductCommandHandler(IProductRepository productRepository, ICategoryRepository categoryRepository, IUnitOfMeasureRepository unitOfMeasureRepository, IUnitOfWork unitOfWork)
    {
        _productRepository = productRepository;
        _categoryRepository = categoryRepository;
        _unitOfMeasureRepository = unitOfMeasureRepository;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result<Product>> Handle(AddProductCommand request, CancellationToken cancellationToken)
    {
        Domain.Entities.Categories.Category? category = await _categoryRepository.GetByIdAsync(request.CategoryId, cancellationToken);
        if (category is null)
        {
            return Result.Failure<Product>("Product.AddProduct", "Category not found");
        }
        UnitOfMeasure? unitOfMeasure = await _unitOfMeasureRepository.GetByIdAsync(request.UnitOfMeasureId, cancellationToken);
        if (unitOfMeasure is null)
        {
            return Result.Failure<Product>("Product.AddProduct", "Unit of measure not found");
        }
        Product? existingProduct = await _productRepository.GetByNameAsync(request.ProductName, cancellationToken);
        if (existingProduct != null)
        {
            return Result.Failure<Product>("Product.AddProduct", "A product with the same name already exists");
        }
        Result<Product> product = Product.Create(request.ProductName, request.Amount, request.Currency, request.StockQuantity, request.SKU, request.Model, request.Details, request.CategoryId, request.UnitOfMeasureId);
        if (product.IsFailure)
        {
            return Result.Failure<Product>(product.Error);
        }

        await _productRepository.AddAsync(product.Value, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Success(product.Value);
    }
}
