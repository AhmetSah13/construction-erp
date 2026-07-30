using ConstructionERP.Domain.Finance;
using FluentValidation;

namespace ConstructionERP.Application.Finance;

public sealed class CustomerReceivableWriteRequestValidator : AbstractValidator<CustomerReceivableWriteRequest>
{
    public CustomerReceivableWriteRequestValidator()
    {
        RuleFor(x => x.CustomerPartyId).NotNull().NotEqual(Guid.Empty);
        RuleFor(x => x.ReceivableDate).NotNull();
        RuleFor(x => x.DueDate).GreaterThanOrEqualTo(x => x.ReceivableDate)
            .When(x => x.DueDate.HasValue && x.ReceivableDate.HasValue)
            .WithMessage("Due date cannot be earlier than receivable date.");
        RuleFor(x => x.Description).NotEmpty().MaximumLength(CustomerReceivable.DescriptionMaxLength);
        RuleFor(x => x.Amount).NotNull().GreaterThan(0m)
            .Must(x => x is null || decimal.Round(x.Value, Money.AmountScale) == x.Value)
            .WithMessage($"Amount must have at most {Money.AmountScale} decimal places.");
        RuleFor(x => x.Currency).NotEmpty().Must(Currencies.IsSupported);
    }
}
