using ConstructionERP.Domain.Inventory;
using FluentValidation;

namespace ConstructionERP.Application.Inventory;

/// <summary>
/// Request rules for creating and updating a warehouse.
/// </summary>
/// <remarks>
/// Uniqueness of the code is not checked here: it needs the database and is decided by
/// <see cref="WarehouseService"/>.
/// </remarks>
public sealed class WarehouseWriteRequestValidator : AbstractValidator<WarehouseWriteRequest>
{
    public WarehouseWriteRequestValidator()
    {
        RuleFor(request => request.Code)
            .NotEmpty().WithMessage("Depo kodu zorunludur.")
            .MaximumLength(Warehouse.CodeMaxLength);

        RuleFor(request => request.Name)
            .NotEmpty().WithMessage("Depo adı zorunludur.")
            .MaximumLength(Warehouse.NameMaxLength);
    }
}
