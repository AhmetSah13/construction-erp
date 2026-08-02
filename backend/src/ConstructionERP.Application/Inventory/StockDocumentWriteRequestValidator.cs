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
        });
    }
}
