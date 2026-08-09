using ConstructionERP.Domain.Common;

namespace ConstructionERP.Domain.Inventory;

/// <summary>
/// Unused material returned by a project against a posted <see cref="ProjectMaterialIssue"/>
/// (ADR-011 INV-06 section 7). Mirrors <see cref="SupplierReturn"/> -&gt;
/// <see cref="GoodsReceiptLine"/> exactly, but recovers the frozen issue cost instead of a
/// commercial payable credit.
/// </summary>
public sealed class ProjectMaterialReturn
{
    public const int ReturnNumberMaxLength = 40;
    public const int NoteMaxLength = 1000;

    private readonly List<ProjectMaterialReturnLine> _lines = [];

    private ProjectMaterialReturn()
    {
        ReturnNumber = string.Empty;
    }

    private ProjectMaterialReturn(
        Guid id,
        string returnNumber,
        ProjectMaterialIssue sourceIssue,
        ProjectMaterialReturnDetails details,
        DateTime utcNow)
    {
        if (id == Guid.Empty)
        {
            throw new DomainRuleViolationException(
                "Project material return identifier is required.");
        }

        Id = id;
        ReturnNumber = TextField.Required(returnNumber, ReturnNumberMaxLength, "Return number");
        ProjectMaterialIssueId = sourceIssue.Id;
        ProjectId = sourceIssue.ProjectId;
        WarehouseId = sourceIssue.WarehouseId;
        Status = ProjectMaterialDocumentStatus.Draft;
        CreatedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;

        Apply(sourceIssue, details);
    }

    public Guid Id { get; private set; }
    public string ReturnNumber { get; private set; }
    public Guid ProjectMaterialIssueId { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid WarehouseId { get; private set; }
    public DateOnly ReturnDate { get; private set; }
    public string? Note { get; private set; }
    public ProjectMaterialDocumentStatus Status { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    public DateTime? PostedAtUtc { get; private set; }
    public DateTime? ReversedAtUtc { get; private set; }
    public IReadOnlyCollection<ProjectMaterialReturnLine> Lines => _lines;

    /// <summary>The cost this return actually recovered once posted; zero while still a draft.</summary>
    public decimal CreditedTotal => _lines.Sum(line => line.CreditedCost ?? 0m);

    public bool IsFullyCredited => _lines.Count > 0 && _lines.All(line => line.CreditedCost is not null);

    public static ProjectMaterialReturn CreateDraft(
        Guid id,
        string returnNumber,
        ProjectMaterialIssue sourceIssue,
        ProjectMaterialReturnDetails details,
        DateTime utcNow) =>
        new(id, returnNumber, sourceIssue, details, utcNow);

    public void Update(
        ProjectMaterialIssue sourceIssue,
        ProjectMaterialReturnDetails details,
        DateTime utcNow)
    {
        EnsureDraft();
        EnsureSameSource(sourceIssue);
        Apply(sourceIssue, details);
        UpdatedAtUtc = utcNow;
    }

    public void Post(IReadOnlyDictionary<Guid, decimal> creditByLineId, DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(creditByLineId);
        EnsureDraft();

        foreach (var line in _lines)
        {
            if (!creditByLineId.TryGetValue(line.Id, out var creditedCost))
            {
                throw new DomainRuleViolationException(
                    "Every project material return line needs a credited cost before posting.");
            }

            line.AllocateCredit(creditedCost);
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
                "Only a posted project material return can be reversed.");
        }

        Status = ProjectMaterialDocumentStatus.Reversed;
        ReversedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;
    }

    public static string GenerateReturnNumber(DateTime utcNow, Guid id)
    {
        var hex = id.ToString("N").ToUpperInvariant();
        return $"PMR-{utcNow:yyyyMMdd}-{hex[^12..]}";
    }

    private void Apply(ProjectMaterialIssue sourceIssue, ProjectMaterialReturnDetails details)
    {
        ArgumentNullException.ThrowIfNull(sourceIssue);
        ArgumentNullException.ThrowIfNull(details);

        if (sourceIssue.Status != ProjectMaterialDocumentStatus.Posted)
        {
            throw new DomainRuleViolationException(
                "A project material return requires a posted issue.");
        }

        if (details.Lines.Count == 0)
        {
            throw new DomainRuleViolationException(
                "At least one project material return line is required.");
        }

        if (details.Lines.Select(line => line.ProjectMaterialIssueLineId).Distinct().Count()
            != details.Lines.Count)
        {
            throw new DomainRuleViolationException(
                "An issue line can appear only once in a project material return.");
        }

        var sourceLines = sourceIssue.Lines.ToDictionary(line => line.Id);

        ReturnDate = details.ReturnDate;
        Note = TextField.Optional(details.Note, NoteMaxLength, "Note");

        _lines.Clear();
        foreach (var line in details.Lines)
        {
            if (!sourceLines.TryGetValue(line.ProjectMaterialIssueLineId, out var sourceLine))
            {
                throw new DomainRuleViolationException(
                    "Every project material return line must reference the source issue.");
            }

            _lines.Add(ProjectMaterialReturnLine.Create(
                Guid.CreateVersion7(), Id, sourceLine, line.Quantity));
        }
    }

    private void EnsureSameSource(ProjectMaterialIssue sourceIssue)
    {
        ArgumentNullException.ThrowIfNull(sourceIssue);
        if (sourceIssue.Id != ProjectMaterialIssueId)
        {
            throw new DomainRuleViolationException(
                "A project material return cannot change its source issue.");
        }
    }

    private void EnsureDraft()
    {
        if (Status != ProjectMaterialDocumentStatus.Draft)
        {
            throw new DomainRuleViolationException(
                "Only a draft project material return can be modified.");
        }
    }
}

public sealed class ProjectMaterialReturnLine
{
    private ProjectMaterialReturnLine()
    {
    }

    private ProjectMaterialReturnLine(
        Guid id,
        Guid projectMaterialReturnId,
        ProjectMaterialIssueLine sourceLine,
        decimal quantity)
    {
        Id = id;
        ProjectMaterialReturnId = projectMaterialReturnId;
        ProjectMaterialIssueLineId = sourceLine.Id;
        ProductId = sourceLine.ProductId;
        UnitOfMeasureId = sourceLine.UnitOfMeasureId;
        Quantity = quantity;
        UnitCost = sourceLine.UnitCost!.Value;
    }

    public Guid Id { get; private set; }
    public Guid ProjectMaterialReturnId { get; private set; }
    public Guid ProjectMaterialIssueLineId { get; private set; }
    public Guid ProductId { get; private set; }
    public Guid UnitOfMeasureId { get; private set; }
    public decimal Quantity { get; private set; }

    /// <summary>Inherited from the source issue line. Informational, six decimals.</summary>
    public decimal UnitCost { get; private set; }

    /// <summary>
    /// The cost this line actually recovered when its return posted, in TRY. Persisted rather
    /// than derived — see <see cref="SupplierReturnLine.CreditedAmount"/> for why. Null while Draft.
    /// </summary>
    public decimal? CreditedCost { get; private set; }

    /// <summary>What this line would recover on its own, before the residual allocation caps it.</summary>
    public decimal IndicativeLineTotal => decimal.Round(
        Quantity * UnitCost, 2, MidpointRounding.AwayFromZero);

    public decimal LineTotal => CreditedCost ?? IndicativeLineTotal;

    internal void AllocateCredit(decimal creditedCost)
    {
        if (creditedCost < 0m)
        {
            throw new DomainRuleViolationException(
                "A project material return credit cannot be negative.");
        }

        if (decimal.Round(creditedCost, 2) != creditedCost)
        {
            throw new DomainRuleViolationException(
                "A project material return credit must have at most two decimal places.");
        }

        CreditedCost = creditedCost;
    }

    public static ProjectMaterialReturnLine Create(
        Guid id,
        Guid projectMaterialReturnId,
        ProjectMaterialIssueLine sourceLine,
        decimal quantity)
    {
        ArgumentNullException.ThrowIfNull(sourceLine);

        if (id == Guid.Empty || projectMaterialReturnId == Guid.Empty)
        {
            throw new DomainRuleViolationException(
                "Project material return line identifiers are required.");
        }

        if (sourceLine.UnitCost is null || sourceLine.LineCost is null)
        {
            throw new DomainRuleViolationException(
                "A project material return can only reference a posted issue line.");
        }

        StockMovement.ValidateQuantity(quantity, StockMovement.QuantityScale);
        if (quantity > sourceLine.Quantity)
        {
            throw new DomainRuleViolationException(
                "A project material return line cannot exceed its issued quantity.");
        }

        return new ProjectMaterialReturnLine(id, projectMaterialReturnId, sourceLine, quantity);
    }
}

public sealed record ProjectMaterialReturnDetails(
    DateOnly ReturnDate,
    string? Note,
    IReadOnlyList<ProjectMaterialReturnLineDetails> Lines);

public sealed record ProjectMaterialReturnLineDetails(
    Guid ProjectMaterialIssueLineId,
    decimal Quantity);
