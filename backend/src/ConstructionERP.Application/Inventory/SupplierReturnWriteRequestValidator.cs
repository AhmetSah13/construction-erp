using FluentValidation;

namespace ConstructionERP.Application.Inventory;

public sealed class SupplierReturnWriteRequestValidator
    : AbstractValidator<SupplierReturnWriteRequest>
{
    public SupplierReturnWriteRequestValidator()
    {
        RuleFor(request => request.GoodsReceiptId).NotEmpty();
        RuleFor(request => request.ReturnDate).NotNull();
        RuleFor(request => request.ExternalReference).MaximumLength(100);
        RuleFor(request => request.Note).MaximumLength(1000);
        RuleFor(request => request.Lines).NotNull().NotEmpty();
        RuleForEach(request => request.Lines)
            .SetValidator(new SupplierReturnLineWriteRequestValidator());
    }
}

public sealed class SupplierReturnLineWriteRequestValidator
    : AbstractValidator<SupplierReturnLineWriteRequest>
{
    public SupplierReturnLineWriteRequestValidator()
    {
        RuleFor(line => line.GoodsReceiptLineId).NotEmpty();

        // Direction is implied by the document: the operator enters a positive quantity to
        // return, never a signed or negative one.
        RuleFor(line => line.Quantity)
            .NotNull().GreaterThan(0m).LessThanOrEqualTo(999_999_999_999.999999m);
    }
}
