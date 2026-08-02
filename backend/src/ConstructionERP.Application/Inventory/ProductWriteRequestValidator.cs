using ConstructionERP.Domain.Inventory;
using FluentValidation;

namespace ConstructionERP.Application.Inventory;

/// <summary>
/// Request rules for creating and updating a product.
/// </summary>
/// <remarks>
/// Uniqueness of the code and the state of the referenced base unit of measure are not checked
/// here: both need the database and are decided by <see cref="ProductService"/>.
/// </remarks>
public sealed class ProductWriteRequestValidator : AbstractValidator<ProductWriteRequest>
{
    public ProductWriteRequestValidator()
    {
        RuleFor(request => request.Code)
            .NotEmpty().WithMessage("Ürün kodu zorunludur.")
            .MaximumLength(Product.CodeMaxLength);

        RuleFor(request => request.Name)
            .NotEmpty().WithMessage("Ürün adı zorunludur.")
            .MaximumLength(Product.NameMaxLength);

        RuleFor(request => request.BaseUnitOfMeasureId)
            .NotEmpty().WithMessage("Temel ölçü birimi zorunludur.")
            .NotEqual(Guid.Empty).WithMessage("Temel ölçü birimi zorunludur.");

        RuleFor(request => request.Barcode).MaximumLength(Product.BarcodeMaxLength);
    }
}
