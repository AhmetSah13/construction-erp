using ConstructionERP.Domain.Finance;
using FluentValidation;

namespace ConstructionERP.Application.Finance;

public sealed class CustomerCollectionWriteRequestValidator : AbstractValidator<CustomerCollectionWriteRequest>
{
    public CustomerCollectionWriteRequestValidator()
    {
        // Exactly one receivable source.
        RuleFor(x => x.CustomerReceivableId)
            .Must((request, _) => HasExactlyOneTarget(request))
            .WithMessage(
                "Supply exactly one target: either customerReceivableId or customerOpeningEntryId.")
            .NotEqual(Guid.Empty);
        RuleFor(x => x.CustomerOpeningEntryId).NotEqual(Guid.Empty);
        RuleFor(x => x.CustomerPartyId).NotNull().NotEqual(Guid.Empty);
        RuleFor(x => x.FinancialAccountId).NotNull().NotEqual(Guid.Empty);
        RuleFor(x => x.CollectionDate).NotNull();
        RuleFor(x => x.Description).MaximumLength(CustomerCollection.DescriptionMaxLength);
        RuleFor(x => x.Amount).NotNull().GreaterThan(0m)
            .Must(x => x is null || decimal.Round(x.Value, Money.AmountScale) == x.Value)
            .WithMessage($"Amount must have at most {Money.AmountScale} decimal places.");
        RuleFor(x => x.Currency).NotEmpty().Must(Currencies.IsSupported);
    }

    private static bool HasExactlyOneTarget(CustomerCollectionWriteRequest request) =>
        request.CustomerReceivableId is not null ^ request.CustomerOpeningEntryId is not null;
}
