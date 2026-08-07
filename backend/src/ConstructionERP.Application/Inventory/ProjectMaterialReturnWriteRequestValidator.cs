using FluentValidation;

namespace ConstructionERP.Application.Inventory;

public sealed class ProjectMaterialReturnWriteRequestValidator
    : AbstractValidator<ProjectMaterialReturnWriteRequest>
{
    public ProjectMaterialReturnWriteRequestValidator()
    {
        RuleFor(request => request.ProjectMaterialIssueId).NotEmpty();
        RuleFor(request => request.ReturnDate).NotNull();
        RuleFor(request => request.Note).MaximumLength(1000);
        RuleFor(request => request.Lines).NotNull().NotEmpty();
        RuleForEach(request => request.Lines)
            .SetValidator(new ProjectMaterialReturnLineWriteRequestValidator());
    }
}

public sealed class ProjectMaterialReturnLineWriteRequestValidator
    : AbstractValidator<ProjectMaterialReturnLineWriteRequest>
{
    public ProjectMaterialReturnLineWriteRequestValidator()
    {
        RuleFor(line => line.ProjectMaterialIssueLineId).NotEmpty();

        // Direction is implied by the document: the operator enters a positive quantity to
        // return, never a signed or negative one.
        RuleFor(line => line.Quantity)
            .NotNull().GreaterThan(0m).LessThanOrEqualTo(999_999_999_999.999999m);
    }
}
