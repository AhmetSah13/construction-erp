using FluentValidation;

namespace ConstructionERP.Application.Inventory;

public sealed class MaterialSaleWriteRequestValidator : AbstractValidator<MaterialSaleWriteRequest>
{
    public MaterialSaleWriteRequestValidator()
    {
        RuleFor(request => request.CustomerPartyId).NotEmpty();
        RuleFor(request => request.WarehouseId).NotEmpty();
        RuleFor(request => request.SaleDate).NotNull();
        RuleFor(request => request.ExternalReference).MaximumLength(100);
        RuleFor(request => request.Note).MaximumLength(1000);
        RuleFor(request => request.CashAmount)
            .NotNull().GreaterThanOrEqualTo(0m);
        RuleFor(request => request.FinancialAccountId)
            .NotEmpty()
            .When(request => request.CashAmount is > 0m)
            .WithMessage("A financial account is required when the cash amount is greater than zero.");
        RuleFor(request => request.FinancialAccountId)
            .Empty()
            .When(request => request.CashAmount is 0m)
            .WithMessage("A financial account cannot be set for a fully credit sale.");
        RuleFor(request => request.Lines).NotNull().NotEmpty();
        RuleForEach(request => request.Lines)
            .SetValidator(new MaterialSaleLineWriteRequestValidator());
    }
}

public sealed class MaterialSaleLineWriteRequestValidator : AbstractValidator<MaterialSaleLineWriteRequest>
{
    public MaterialSaleLineWriteRequestValidator()
    {
        RuleFor(line => line.ProductId).NotEmpty();
        RuleFor(line => line.Quantity)
            .NotNull().GreaterThan(0m).LessThanOrEqualTo(999_999_999_999.999999m);
        RuleFor(line => line.UnitPrice)
            .NotNull().GreaterThan(0m);
    }
}
