using FluentValidation;

namespace ConstructionERP.Application.Inventory;

public sealed class CustomerReturnWriteRequestValidator : AbstractValidator<CustomerReturnWriteRequest>
{
    public CustomerReturnWriteRequestValidator()
    {
        RuleFor(request => request.MaterialSaleId).NotEmpty();
        RuleFor(request => request.ReturnDate).NotNull();
        RuleFor(request => request.Note).MaximumLength(1000);
        RuleFor(request => request.Lines).NotNull().NotEmpty();
        RuleForEach(request => request.Lines)
            .SetValidator(new CustomerReturnLineWriteRequestValidator());
    }
}

public sealed class CustomerReturnLineWriteRequestValidator : AbstractValidator<CustomerReturnLineWriteRequest>
{
    public CustomerReturnLineWriteRequestValidator()
    {
        RuleFor(line => line.MaterialSaleLineId).NotEmpty();
        RuleFor(line => line.Quantity)
            .NotNull().GreaterThan(0m).LessThanOrEqualTo(999_999_999_999.999999m);
    }
}
