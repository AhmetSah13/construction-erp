using ConstructionERP.Domain.Inventory;
using FluentValidation;

namespace ConstructionERP.Application.Inventory;

/// <summary>
/// Request rules for creating and updating a unit of measure.
/// </summary>
/// <remarks>
/// Uniqueness of the code is not checked here: it needs the database and is decided by
/// <see cref="UnitOfMeasureService"/>.
/// </remarks>
public sealed class UnitOfMeasureWriteRequestValidator : AbstractValidator<UnitOfMeasureWriteRequest>
{
    public UnitOfMeasureWriteRequestValidator()
    {
        RuleFor(request => request.Code)
            .NotEmpty().WithMessage("Code is required.")
            .MaximumLength(UnitOfMeasure.CodeMaxLength);

        RuleFor(request => request.Name)
            .NotEmpty().WithMessage("Name is required.")
            .MaximumLength(UnitOfMeasure.NameMaxLength);
    }
}
