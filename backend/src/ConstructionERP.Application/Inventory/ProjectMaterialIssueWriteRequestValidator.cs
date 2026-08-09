using FluentValidation;

namespace ConstructionERP.Application.Inventory;

public sealed class ProjectMaterialIssueWriteRequestValidator
    : AbstractValidator<ProjectMaterialIssueWriteRequest>
{
    public ProjectMaterialIssueWriteRequestValidator()
    {
        RuleFor(request => request.ProjectId).NotEmpty();
        RuleFor(request => request.WarehouseId).NotEmpty();
        RuleFor(request => request.IssueDate).NotNull();
        RuleFor(request => request.Note).MaximumLength(1000);
        RuleFor(request => request.Lines).NotNull().NotEmpty();
        RuleForEach(request => request.Lines)
            .SetValidator(new ProjectMaterialIssueLineWriteRequestValidator());
    }
}

public sealed class ProjectMaterialIssueLineWriteRequestValidator
    : AbstractValidator<ProjectMaterialIssueLineWriteRequest>
{
    public ProjectMaterialIssueLineWriteRequestValidator()
    {
        RuleFor(line => line.ProductId).NotEmpty();

        // The operator never enters a cost: cost is decided by the value ledger at post time
        // (ADR-011 INV-06 section 6.1).
        RuleFor(line => line.Quantity)
            .NotNull().GreaterThan(0m).LessThanOrEqualTo(999_999_999_999.999999m);
    }
}
