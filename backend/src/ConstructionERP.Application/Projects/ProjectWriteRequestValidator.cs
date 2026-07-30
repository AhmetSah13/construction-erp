using ConstructionERP.Domain.Projects;
using FluentValidation;

namespace ConstructionERP.Application.Projects;

/// <summary>
/// Request rules for creating and updating a project.
/// </summary>
/// <remarks>
/// Uniqueness of the code and the state of the referenced customer are not checked here:
/// both need the database and are decided by <see cref="ProjectService"/>.
/// </remarks>
public sealed class ProjectWriteRequestValidator : AbstractValidator<ProjectWriteRequest>
{
    public ProjectWriteRequestValidator()
    {
        RuleFor(request => request.Code)
            .NotEmpty().WithMessage("Code is required.")
            .MaximumLength(Project.CodeMaxLength);

        RuleFor(request => request.Name)
            .NotEmpty().WithMessage("Name is required.")
            .MaximumLength(Project.NameMaxLength);

        RuleFor(request => request.Location).MaximumLength(Project.LocationMaxLength);

        RuleFor(request => request.Status)
            .Must(status => status is null || Enum.IsDefined(status.Value))
            .WithMessage("Status must be Draft, Active, OnHold, Completed or Cancelled.");

        RuleFor(request => request.CustomerPartyId)
            .NotEqual(Guid.Empty).WithMessage("Select a valid customer.");

        RuleFor(request => request.ExpectedEndDate)
            .Must((request, expectedEndDate) =>
                expectedEndDate is null
                || request.StartDate is null
                || expectedEndDate >= request.StartDate)
            .WithMessage("The expected end date cannot be earlier than the start date.");
    }
}
