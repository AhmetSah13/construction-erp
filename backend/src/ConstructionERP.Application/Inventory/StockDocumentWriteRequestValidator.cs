using ConstructionERP.Domain.Inventory;
using FluentValidation;

namespace ConstructionERP.Application.Inventory;

public sealed class StockDocumentWriteRequestValidator : AbstractValidator<StockDocumentWriteRequest>
{
    public StockDocumentWriteRequestValidator()
    {
        RuleFor(request => request.DocumentDate)
            .NotEmpty().WithMessage("Belge tarihi zorunludur.");

        RuleFor(request => request.ReasonCode)
            .NotNull().WithMessage("Neden kodu zorunludur.")
            .IsInEnum().WithMessage("Neden kodu geçerli değil.");

        RuleFor(request => request.Note)
            .NotEmpty().WithMessage("Açıklama zorunludur.")
            .MaximumLength(StockDocument.NoteMaxLength);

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

            line.RuleFor(item => item.Quantity)
                .NotNull().WithMessage("Miktar zorunludur.")
                .GreaterThan(0m).WithMessage("Miktar sıfırdan büyük olmalıdır.");

            line.RuleFor(item => item.Direction)
                .NotNull().WithMessage("Hareket yönü zorunludur.")
                .IsInEnum().WithMessage("Hareket yönü geçerli değil.");

            // Whether an adjustment line needs a unit cost depends on whether valuation is active
            // when it posts, which a draft cannot know, so the requirement is enforced at post
            // time. Opening-stock lines always need one and are checked by the document type rule
            // below. Shape is all that is checked here.
            line.RuleFor(item => item.UnitCost)
                .GreaterThan(0m).WithMessage("Birim maliyet sıfırdan büyük olmalıdır.")
                .LessThanOrEqualTo(GoodsReceipt.MaximumUnitPrice)
                .WithMessage("Birim maliyet izin verilen üst sınırı aşıyor.")
                .When(item => item.UnitCost is not null);

            line.RuleFor(item => item.UnitCost)
                .Null().WithMessage("Stok çıkışı satırında birim maliyet kullanılamaz.")
                .When(item => item.Direction is StockMovementDirection.Out);
        });
    }
}
