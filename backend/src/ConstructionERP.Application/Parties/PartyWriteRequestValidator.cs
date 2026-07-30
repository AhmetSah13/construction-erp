using System.Text.RegularExpressions;
using ConstructionERP.Domain.Parties;
using FluentValidation;

namespace ConstructionERP.Application.Parties;

/// <summary>
/// Request rules for creating and updating a party.
/// </summary>
/// <remarks>
/// These mirror the invariants <see cref="Party"/> enforces. The duplication is deliberate:
/// the validator exists to answer a caller with every problem at once, while the entity
/// refuses the first one it meets and cannot be bypassed.
/// </remarks>
public sealed partial class PartyWriteRequestValidator : AbstractValidator<PartyWriteRequest>
{
    public PartyWriteRequestValidator()
    {
        RuleFor(request => request.DisplayName)
            .NotEmpty().WithMessage("Display name is required.")
            .MaximumLength(Party.DisplayNameMaxLength);

        RuleFor(request => request.Kind)
            .NotNull().WithMessage("Kind is required.")
            .Must(kind => kind is null || Enum.IsDefined(kind.Value))
            .WithMessage("Kind must be Person or Organization.");

        RuleFor(request => request.Roles)
            .NotNull().WithMessage("At least one role is required.")
            .Must(roles => roles is null || roles.Count > 0)
            .WithMessage("At least one role is required.")
            .Must(roles => roles is null || roles.Distinct().Count() == roles.Count)
            .WithMessage("A role cannot be selected twice.")
            .Must(roles => roles is null || roles.All(Enum.IsDefined))
            .WithMessage("Roles must be Customer, Supplier, Subcontractor or Other.");

        RuleFor(request => request.TaxNumber).MaximumLength(Party.TaxNumberMaxLength);
        RuleFor(request => request.TaxOffice).MaximumLength(Party.TaxOfficeMaxLength);
        RuleFor(request => request.Phone).MaximumLength(Party.PhoneMaxLength);
        RuleFor(request => request.Address).MaximumLength(Party.AddressMaxLength);

        RuleFor(request => request.Email)
            .MaximumLength(Party.EmailMaxLength)
            // Deliberately permissive. Whether an address can receive mail is not something a
            // pattern can decide; this only catches obvious typing mistakes.
            .Must(email => string.IsNullOrWhiteSpace(email) || EmailPattern().IsMatch(email.Trim()))
            .WithMessage("Enter a valid email address.");
    }

    [GeneratedRegex(@"^\S+@\S+\.\S+$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex EmailPattern();
}
