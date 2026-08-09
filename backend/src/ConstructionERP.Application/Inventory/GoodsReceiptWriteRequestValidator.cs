using FluentValidation;

namespace ConstructionERP.Application.Inventory;

public sealed class GoodsReceiptWriteRequestValidator : AbstractValidator<GoodsReceiptWriteRequest>
{
    public GoodsReceiptWriteRequestValidator()
    {
        RuleFor(request => request.SupplierPartyId).NotEmpty();
        RuleFor(request => request.WarehouseId).NotEmpty();
        RuleFor(request => request.ReceiptDate).NotNull();
        RuleFor(request => request.Currency)
            .NotEmpty()
            .Must(value => string.Equals(value?.Trim(), "TRY", StringComparison.OrdinalIgnoreCase))
            .WithMessage("Mal kabulünde yalnızca TRY kullanılabilir.");
        RuleFor(request => request.ExternalInvoiceNumber).MaximumLength(100);
        RuleFor(request => request.ExternalDispatchNumber).MaximumLength(100);
        RuleFor(request => request.ExternalOrderReference).MaximumLength(100);
        RuleFor(request => request.Note).MaximumLength(1000);
        RuleFor(request => request.Lines).NotNull().NotEmpty();
        RuleForEach(request => request.Lines).SetValidator(new GoodsReceiptLineWriteRequestValidator());
    }
}

public sealed class GoodsReceiptLineWriteRequestValidator
    : AbstractValidator<GoodsReceiptLineWriteRequest>
{
    public GoodsReceiptLineWriteRequestValidator()
    {
        RuleFor(line => line.ProductId).NotEmpty();
        RuleFor(line => line.Quantity)
            .NotNull().GreaterThan(0m).LessThanOrEqualTo(999_999_999_999.999999m);
        RuleFor(line => line.UnitPrice)
            .NotNull().GreaterThan(0m).LessThanOrEqualTo(999_999_999_999.999999m)
            .Must(value => value is null || decimal.Round(value.Value, 6) == value.Value)
            .WithMessage("Birim fiyat en fazla 6 ondalık basamak içerebilir.");
    }
}
