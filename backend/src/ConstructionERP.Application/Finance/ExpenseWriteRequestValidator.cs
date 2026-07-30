using ConstructionERP.Domain.Finance;
using FluentValidation;

namespace ConstructionERP.Application.Finance;

/// <summary>
/// Request rules for creating and updating a draft expense.
/// </summary>
/// <remarks>
/// Supplier and project existence, archive state and roles are decided by
/// <see cref="ExpenseService"/> because they need the database.
/// </remarks>
public sealed class ExpenseWriteRequestValidator : AbstractValidator<ExpenseWriteRequest>
{
    public ExpenseWriteRequestValidator()
    {
        RuleFor(request => request.SupplierPartyId)
            .NotNull().WithMessage("Supplier is required.")
            .NotEqual(Guid.Empty).WithMessage("Select a valid supplier.");

        RuleFor(request => request.ProjectId)
            .NotEqual(Guid.Empty).WithMessage("Select a valid project.");

        RuleFor(request => request.ExpenseDate)
            .NotNull().WithMessage("Expense date is required.");

        RuleFor(request => request.Description)
            .NotEmpty().WithMessage("Description is required.")
            .MaximumLength(Expense.DescriptionMaxLength);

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
}
