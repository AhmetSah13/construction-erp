using ConstructionERP.Domain.Common;

namespace ConstructionERP.Domain.Inventory;

/// <summary>
/// Warehouse material issued to a project (ADR-011 INV-06 section 6). The operator never enters a
/// cost: cost is decided by the value ledger at post time and frozen on each line.
/// </summary>
public sealed class ProjectMaterialIssue
{
    public const int IssueNumberMaxLength = 40;
    public const int NoteMaxLength = 1000;

    private readonly List<ProjectMaterialIssueLine> _lines = [];

    private ProjectMaterialIssue()
    {
        IssueNumber = string.Empty;
    }

    private ProjectMaterialIssue(
        Guid id,
        string issueNumber,
        ProjectMaterialIssueDetails details,
        DateTime utcNow)
    {
        if (id == Guid.Empty)
        {
            throw new DomainRuleViolationException("Project material issue identifier is required.");
        }

        Id = id;
        IssueNumber = TextField.Required(issueNumber, IssueNumberMaxLength, "Issue number");
        Status = ProjectMaterialDocumentStatus.Draft;
        CreatedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;

        Apply(details);
    }

    public Guid Id { get; private set; }
    public string IssueNumber { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid WarehouseId { get; private set; }
    public DateOnly IssueDate { get; private set; }
    public string? Note { get; private set; }
    public ProjectMaterialDocumentStatus Status { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    public DateTime? PostedAtUtc { get; private set; }
    public DateTime? ReversedAtUtc { get; private set; }
    public IReadOnlyCollection<ProjectMaterialIssueLine> Lines => _lines;

    /// <summary>The frozen project cost once posted; zero while still a draft.</summary>
    public decimal TotalCost => _lines.Sum(line => line.LineCost ?? 0m);

    public static ProjectMaterialIssue CreateDraft(
        Guid id,
        string issueNumber,
        ProjectMaterialIssueDetails details,
        DateTime utcNow) =>
        new(id, issueNumber, details, utcNow);

    public void Update(ProjectMaterialIssueDetails details, DateTime utcNow)
    {
        EnsureDraft();
        Apply(details);
        UpdatedAtUtc = utcNow;
    }

    /// <summary>
    /// Freezes the issue with the cost each line was allocated by the value ledger.
    /// </summary>
    /// <param name="costByLineId">
    /// The (UnitCost, LineCost) pair decided under lock, keyed by issue line. Every line must
    /// appear: a posted issue without a recorded cost could never restore a symmetric reversal.
    /// </param>
    public void Post(
        IReadOnlyDictionary<Guid, (decimal UnitCost, decimal LineCost)> costByLineId,
        DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(costByLineId);
        EnsureDraft();

        foreach (var line in _lines)
        {
            if (!costByLineId.TryGetValue(line.Id, out var cost))
            {
                throw new DomainRuleViolationException(
                    "Every project material issue line needs a frozen cost before posting.");
            }

            line.Freeze(cost.UnitCost, cost.LineCost);
        }

        Status = ProjectMaterialDocumentStatus.Posted;
        PostedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;
    }

    public void MarkReversed(DateTime utcNow)
    {
        if (Status != ProjectMaterialDocumentStatus.Posted)
        {
            throw new DomainRuleViolationException(
                "Only a posted project material issue can be reversed.");
        }

        Status = ProjectMaterialDocumentStatus.Reversed;
        ReversedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;
    }

    public static string GenerateIssueNumber(DateTime utcNow, Guid id)
    {
        var hex = id.ToString("N").ToUpperInvariant();
        return $"PMI-{utcNow:yyyyMMdd}-{hex[^12..]}";
    }

    private void Apply(ProjectMaterialIssueDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);

        if (details.ProjectId == Guid.Empty)
        {
            throw new DomainRuleViolationException("Project is required.");
        }

        if (details.WarehouseId == Guid.Empty)
        {
            throw new DomainRuleViolationException("Warehouse is required.");
        }

        if (details.Lines.Count == 0)
        {
            throw new DomainRuleViolationException("At least one issue line is required.");
        }

        ProjectId = details.ProjectId;
        WarehouseId = details.WarehouseId;
        IssueDate = details.IssueDate;
        Note = TextField.Optional(details.Note, NoteMaxLength, "Note");

        _lines.Clear();
        foreach (var line in details.Lines)
        {
            _lines.Add(ProjectMaterialIssueLine.Create(
                Guid.CreateVersion7(), Id, line));
        }
    }

    private void EnsureDraft()
    {
        if (Status != ProjectMaterialDocumentStatus.Draft)
        {
            throw new DomainRuleViolationException(
                "Only a draft project material issue can be modified.");
        }
    }
}

public sealed class ProjectMaterialIssueLine
{
    private ProjectMaterialIssueLine()
    {
    }

    private ProjectMaterialIssueLine(
        Guid id,
        Guid projectMaterialIssueId,
        Guid productId,
        Guid unitOfMeasureId,
        decimal quantity)
    {
        Id = id;
        ProjectMaterialIssueId = projectMaterialIssueId;
        ProductId = productId;
        UnitOfMeasureId = unitOfMeasureId;
        Quantity = quantity;
    }

    public Guid Id { get; private set; }
    public Guid ProjectMaterialIssueId { get; private set; }
    public Guid ProductId { get; private set; }
    public Guid UnitOfMeasureId { get; private set; }
    public decimal Quantity { get; private set; }

    /// <summary>The unrounded average the pair carried at post time. Informational, six decimals.</summary>
    public decimal? UnitCost { get; private set; }

    /// <summary>
    /// The authoritative frozen project cost of this line, at two decimals. Null while Draft,
    /// immutable once Posted. Later receipts never change this value (ADR-011 INV-06 section 6.2).
    /// </summary>
    public decimal? LineCost { get; private set; }

    internal void Freeze(decimal unitCost, decimal lineCost)
    {
        if (LineCost is not null)
        {
            throw new DomainRuleViolationException(
                "A project material issue line cannot be frozen twice.");
        }

        if (unitCost <= 0m || lineCost <= 0m)
        {
            throw new DomainRuleViolationException(
                "A project material issue line must freeze a positive cost.");
        }

        UnitCost = unitCost;
        LineCost = lineCost;
    }

    public static ProjectMaterialIssueLine Create(
        Guid id,
        Guid projectMaterialIssueId,
        ProjectMaterialIssueLineDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);

        if (id == Guid.Empty || projectMaterialIssueId == Guid.Empty
            || details.ProductId == Guid.Empty || details.UnitOfMeasureId == Guid.Empty)
        {
            throw new DomainRuleViolationException(
                "Project material issue line identifiers are required.");
        }

        StockMovement.ValidateQuantity(details.Quantity, StockMovement.QuantityScale);

        return new ProjectMaterialIssueLine(
            id, projectMaterialIssueId, details.ProductId, details.UnitOfMeasureId,
            details.Quantity);
    }
}

public sealed record ProjectMaterialIssueDetails(
    Guid ProjectId,
    Guid WarehouseId,
    DateOnly IssueDate,
    string? Note,
    IReadOnlyList<ProjectMaterialIssueLineDetails> Lines);

public sealed record ProjectMaterialIssueLineDetails(
    Guid ProductId,
    Guid UnitOfMeasureId,
    decimal Quantity);
