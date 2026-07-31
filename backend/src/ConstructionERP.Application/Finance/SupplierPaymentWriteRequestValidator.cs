using ConstructionERP.Domain.Finance;
using FluentValidation;

namespace ConstructionERP.Application.Finance;

public sealed class SupplierPaymentWriteRequestValidator : AbstractValidator<SupplierPaymentWriteRequest>
{
    public SupplierPaymentWriteRequestValidator()
    {
        // Exactly one payable source. The message names both options so a client that sent
        // neither, or both, is told what the endpoint actually accepts.
        RuleFor(request => request.ExpenseId)
            .Must((request, _) => HasExactlyOneTarget(request))
            .WithMessage(
                "Supply exactly one target: either expenseId or supplierOpeningEntryId.")
            .NotEqual(Guid.Empty).WithMessage("Select a valid expense.");

        RuleFor(request => request.SupplierOpeningEntryId)
            .NotEqual(Guid.Empty).WithMessage("Select a valid supplier opening entry.");

        RuleFor(request => request.SupplierPartyId)
            .NotNull().WithMessage("Supplier is required.")
            .NotEqual(Guid.Empty).WithMessage("Select a valid supplier.");

        RuleFor(request => request.FinancialAccountId)
            .NotNull().WithMessage("Financial account is required.")
            .NotEqual(Guid.Empty).WithMessage("Select a valid financial account.");

        RuleFor(request => request.PaymentDate)
            .NotNull().WithMessage("Payment date is required.");

        RuleFor(request => request.Description)
            .MaximumLength(SupplierPayment.DescriptionMaxLength);

        RuleFor(request => request.Amount)
            .NotNull().WithMessage("Amount is required.")
            .GreaterThan(0m).WithMessage("Amount must be greater than zero.")
            .Must(amount => amount is null || decimal.Round(amount.Value, Money.AmountScale) == amount.Value)
            .WithMessage($"Amount must have at most {Money.AmountScale} decimal places.");

        RuleFor(request => request.Currency)
            .NotEmpty().WithMessage("Currency is required.")
            .MaximumLength(Currencies.CodeMaxLength)
            .Must(Currencies.IsSupported)
            .WithMessage($"Currency must be {Currencies.Try} in this version.");
    }

    private static bool HasExactlyOneTarget(SupplierPaymentWriteRequest request) =>
        request.ExpenseId is not null ^ request.SupplierOpeningEntryId is not null;
}
