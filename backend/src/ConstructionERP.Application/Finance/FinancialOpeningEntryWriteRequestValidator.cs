using ConstructionERP.Domain.Finance;
using FluentValidation;

namespace ConstructionERP.Application.Finance;

/// <summary>
/// Shape rules for an opening-entry body. Whether the referenced party, project and account
/// exist, are active and hold the right role is decided by
/// <see cref="FinancialOpeningEntryService"/>, which can read them.
/// </summary>
public sealed class FinancialOpeningEntryWriteRequestValidator
    : AbstractValidator<FinancialOpeningEntryWriteRequest>
{
    public FinancialOpeningEntryWriteRequestValidator()
    {
        RuleFor(request => request.Type).NotNull().IsInEnum();

        RuleFor(request => request.OpeningDate).NotNull();

        RuleFor(request => request.Description)
            .NotEmpty()
            .MaximumLength(FinancialOpeningEntry.DescriptionMaxLength);

        RuleFor(request => request.Currency).NotEmpty().Must(Currencies.IsSupported);

        RuleFor(request => request.Amount)
            .NotNull()
            .Must(amount => amount is null || decimal.Round(amount.Value, Money.AmountScale) == amount.Value)
            .WithMessage($"Amount must have at most {Money.AmountScale} decimal places.");

        // Party openings: a positive amount owed to or by a named party, never an account.
        When(IsPartyOpening, () =>
        {
            RuleFor(request => request.PartyId).NotNull().NotEqual(Guid.Empty);

            RuleFor(request => request.FinancialAccountId)
                .Null()
                .WithMessage("A supplier or customer opening cannot name a financial account.");

            RuleFor(request => request.Amount)
                .GreaterThan(0m)
                .WithMessage("A supplier or customer opening amount must be greater than zero.");

            RuleFor(request => request.ProjectId).NotEqual(Guid.Empty);
        });

        // Account openings: a signed, non-zero account position with no party or project.
        When(request => request.Type == FinancialOpeningEntryType.FinancialAccountBalance, () =>
        {
            RuleFor(request => request.FinancialAccountId).NotNull().NotEqual(Guid.Empty);

            RuleFor(request => request.PartyId)
                .Null()
                .WithMessage("An account opening cannot name a party.");

            RuleFor(request => request.ProjectId)
                .Null()
                .WithMessage("An account opening cannot name a project.");

            RuleFor(request => request.Amount)
                .Must(amount => amount != 0m)
                .WithMessage("An account opening amount cannot be zero.");
        });
    }

    private static bool IsPartyOpening(FinancialOpeningEntryWriteRequest request) =>
        request.Type is FinancialOpeningEntryType.SupplierPayable
            or FinancialOpeningEntryType.CustomerReceivable;
}
