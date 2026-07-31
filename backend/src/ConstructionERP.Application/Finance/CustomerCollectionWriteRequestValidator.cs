using ConstructionERP.Domain.Finance;
using FluentValidation;

namespace ConstructionERP.Application.Finance;

public sealed class CustomerCollectionWriteRequestValidator : AbstractValidator<CustomerCollectionWriteRequest>
{
    public CustomerCollectionWriteRequestValidator()
    {
        RuleFor(x => x.CustomerReceivableId).NotNull().NotEqual(Guid.Empty);
        RuleFor(x => x.CustomerPartyId).NotNull().NotEqual(Guid.Empty);
        RuleFor(x => x.FinancialAccountId).NotNull().NotEqual(Guid.Empty);
        RuleFor(x => x.CollectionDate).NotNull();
        RuleFor(x => x.Description).MaximumLength(CustomerCollection.DescriptionMaxLength);
        RuleFor(x => x.Amount).NotNull().GreaterThan(0m)
            .Must(x => x is null || decimal.Round(x.Value, Money.AmountScale) == x.Value)
            .WithMessage($"Amount must have at most {Money.AmountScale} decimal places.");
        RuleFor(x => x.Currency).NotEmpty().Must(Currencies.IsSupported);
    }
}
