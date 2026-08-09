using ConstructionERP.Domain.Inventory;
using FluentValidation;

namespace ConstructionERP.Application.Inventory;

public sealed class StockValuationOpeningWriteRequestValidator
    : AbstractValidator<StockValuationOpeningWriteRequest>
{
    public StockValuationOpeningWriteRequestValidator()
    {
        RuleFor(request => request.DocumentDate)
            .NotEmpty().WithMessage("Belge tarihi zorunludur.");

        RuleFor(request => request.Note)
            .MaximumLength(StockValuationOpening.NoteMaxLength);

        RuleFor(request => request.Lines)
            .NotNull().WithMessage("En az bir satır zorunludur.")
            .Must(lines => lines is { Count: > 0 }).WithMessage("En az bir satır zorunludur.");

        RuleForEach(request => request.Lines).ChildRules(line =>
        {
            line.RuleFor(item => item.ProductId)
                .NotEmpty().WithMessage("Ürün zorunludur.")
                .NotEqual(Guid.Empty).WithMessage("Ürün zorunludur.");

            line.RuleFor(item => item.WarehouseId)
                .NotEmpty().WithMessage("Depo zorunludur.")
                .NotEqual(Guid.Empty).WithMessage("Depo zorunludur.");

            // Zero is refused rather than accepted and rounded away: stock valued at zero could
            // never be issued, because issuing at zero cost is itself refused.
            line.RuleFor(item => item.OpeningUnitCost)
                .NotNull().WithMessage("Birim maliyet zorunludur.")
                .GreaterThan(0m).WithMessage("Birim maliyet sıfırdan büyük olmalıdır.")
                .LessThanOrEqualTo(GoodsReceipt.MaximumUnitPrice)
                .WithMessage("Birim maliyet izin verilen üst sınırı aşıyor.");
        });
    }
}
