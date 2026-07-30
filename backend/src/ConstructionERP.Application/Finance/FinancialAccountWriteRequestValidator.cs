using ConstructionERP.Domain.Finance;
using FluentValidation;

namespace ConstructionERP.Application.Finance;

public sealed class FinancialAccountWriteRequestValidator : AbstractValidator<FinancialAccountWriteRequest>
{
    public FinancialAccountWriteRequestValidator()
    {
        RuleFor(request => request.Code)
            .NotEmpty().WithMessage("Code is required.")
            .MaximumLength(FinancialAccount.CodeMaxLength);

        RuleFor(request => request.Name)
            .NotEmpty().WithMessage("Name is required.")
            .MaximumLength(FinancialAccount.NameMaxLength);

        RuleFor(request => request.Type)
            .NotNull().WithMessage("Type is required.")
            .Must(type => type is null || Enum.IsDefined(type.Value))
            .WithMessage("Type must be Cash or Bank.");

        RuleFor(request => request.Currency)
            .NotEmpty().WithMessage("Currency is required.")
            .MaximumLength(Currencies.CodeMaxLength)
            .Must(Currencies.IsSupported)
            .WithMessage($"Currency must be {Currencies.Try} in this version.");
    }
}
