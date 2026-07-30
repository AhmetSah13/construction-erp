using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Finance;

namespace ConstructionERP.Application.Finance;

/// <summary>Query parameters for a supplier party statement.</summary>
public sealed record PartyStatementQuery(
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    Guid? ProjectId = null,
    int? Page = null,
    int? PageSize = null);

/// <summary>
/// Derived supplier current-account statement. Balances come only from
/// <see cref="FinancialMovement"/> rows (ADR-007).
/// </summary>
public sealed record PartyStatementResponse(
    Guid PartyId,
    string PartyDisplayName,
    string Currency,
    DateOnly? FromDate,
    DateOnly? ToDate,
    Guid? ProjectId,
    decimal OpeningBalance,
    decimal TotalDebit,
    decimal TotalCredit,
    decimal ClosingBalance,
    PagedResult<PartyStatementRow> Rows);

public sealed record PartyStatementRow(
    Guid MovementId,
    DateOnly Date,
    FinancialMovementKind MovementType,
    string ReferenceNumber,
    string Description,
    Guid? ProjectId,
    string? ProjectCode,
    string? ProjectName,
    decimal Debit,
    decimal Credit,
    decimal RunningBalance);

/// <summary>Query parameters for a project cost summary.</summary>
public sealed record ProjectCostSummaryQuery(
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    bool IncludeMonthlyBreakdown = false);

/// <summary>
/// Project cost from expense liability movements only. Supplier payments are informational
/// and do not reduce <see cref="NetProjectCost"/>.
/// </summary>
public sealed record ProjectCostSummaryResponse(
    Guid ProjectId,
    string ProjectCode,
    string ProjectName,
    string Currency,
    DateOnly? FromDate,
    DateOnly? ToDate,
    decimal PostedExpenseAmount,
    decimal ReversedExpenseAmount,
    decimal NetProjectCost,
    decimal SupplierPaymentAmount,
    int PostedExpenseCount,
    IReadOnlyList<ProjectCostMonthlyBreakdown> MonthlyBreakdown);

public sealed record ProjectCostMonthlyBreakdown(
    int Year,
    int Month,
    decimal PostedExpenseAmount,
    decimal ReversedExpenseAmount,
    decimal NetProjectCost,
    decimal SupplierPaymentAmount);

/// <summary>
/// Cash/bank account movement totals. Not a real-world bank balance: opening balances and
/// collections are not modelled yet.
/// </summary>
public sealed record FinancialAccountSummaryResponse(
    Guid FinancialAccountId,
    string Code,
    string Name,
    string Currency,
    decimal TotalOutflow,
    decimal TotalReversedOutflow,
    decimal NetMovementAmount);

public sealed record FinancialAccountMovementListQuery(
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    int? Page = null,
    int? PageSize = null);

public sealed record FinancialAccountMovementListResponse(
    Guid FinancialAccountId,
    string Currency,
    DateOnly? FromDate,
    DateOnly? ToDate,
    PagedResult<FinancialAccountMovementRow> Rows);

public sealed record FinancialAccountMovementRow(
    Guid MovementId,
    DateOnly Date,
    FinancialMovementKind MovementType,
    string ReferenceNumber,
    string Description,
    Guid? PartyId,
    string? PartyDisplayName,
    Guid ExpenseId,
    string? ExpenseNumber,
    decimal SignedAmount,
    decimal Outflow,
    decimal ReversedOutflow);
