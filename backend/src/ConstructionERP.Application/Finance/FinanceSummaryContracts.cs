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
    decimal RunningBalance,
    string MovementLabel = "",
    Guid? FinancialOpeningEntryId = null);

/// <summary>Query parameters for a project cost summary.</summary>
public sealed record ProjectCostSummaryQuery(
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    bool IncludeMonthlyBreakdown = false);

/// <summary>
/// Project cost from expense liability movements only. Supplier payments are informational
/// and do not reduce <see cref="NetProjectCost"/>.
/// </summary>
/// <remarks>
/// An opening supplier payable is a debt the company already had; it is not a new project
/// expense, so it is deliberately excluded from <see cref="PostedExpenseAmount"/> and
/// <see cref="NetProjectCost"/> and reported separately (ADR-010).
/// </remarks>
/// <remarks>
/// <see cref="MaterialIssueCostAmount"/>, <see cref="MaterialReturnCreditAmount"/> and
/// <see cref="NetMaterialCost"/> are additive fields from the ADR-011 / ADR-007 INV-06 amendment:
/// posted, non-reversed project material issue/return cost, sourced from
/// <c>FinancialPositionType.ProjectCost</c> movements only. They never change the meaning of
/// <see cref="NetProjectCost"/>, which stays net posted operational supplier expense.
/// <see cref="TotalProjectCost"/> is the explicit sum of the two: operational expense plus
/// material cost.
/// </remarks>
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
    IReadOnlyList<ProjectCostMonthlyBreakdown> MonthlyBreakdown,
    decimal OpeningSupplierPayableAmount = 0m,
    decimal OutstandingSupplierPosition = 0m,
    decimal OpeningSupplierPayableSettledAmount = 0m,
    decimal MaterialIssueCostAmount = 0m,
    decimal MaterialReturnCreditAmount = 0m,
    decimal NetMaterialCost = 0m,
    decimal TotalProjectCost = 0m);

public sealed record ProjectCostMonthlyBreakdown(
    int Year,
    int Month,
    decimal PostedExpenseAmount,
    decimal ReversedExpenseAmount,
    decimal NetProjectCost,
    decimal SupplierPaymentAmount);

/// <summary>
/// Cash/bank account totals derived from the records entered into this application.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="NetMovementAmount"/> keeps its established meaning: operational inflow and
/// outflow only, excluding opening balances. <see cref="DerivedSystemBalance"/> adds the
/// opening position on top:
/// </para>
/// <para>
/// <c>DerivedSystemBalance = OpeningBalanceAmount + TotalInflow − TotalReversedInflow −
/// TotalOutflow + TotalReversedOutflow</c>
/// </para>
/// <para>
/// It is not a bank-confirmed balance, a reconciled balance or an official bank balance. It is
/// what this application's own records add up to (ADR-010).
/// </para>
/// </remarks>
public sealed record FinancialAccountSummaryResponse(
    Guid FinancialAccountId,
    string Code,
    string Name,
    string Currency,
    decimal TotalInflow,
    decimal TotalReversedInflow,
    decimal TotalOutflow,
    decimal TotalReversedOutflow,
    decimal NetMovementAmount,
    decimal OpeningBalanceAmount = 0m,
    decimal DerivedSystemBalance = 0m);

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
    Guid? ExpenseId,
    string? ExpenseNumber,
    Guid? SupplierPaymentId,
    Guid? CustomerReceivableId,
    Guid? CustomerCollectionId,
    decimal SignedAmount,
    decimal Inflow,
    decimal ReversedInflow,
    decimal Outflow,
    decimal ReversedOutflow,
    Guid? FinancialOpeningEntryId = null);

public sealed record ReceivableStatementQuery(DateOnly? FromDate = null, DateOnly? ToDate = null,
    Guid? ProjectId = null, int? Page = null, int? PageSize = null);

public sealed record ReceivableStatementResponse(Guid PartyId, string PartyDisplayName,
    string Currency, DateOnly? FromDate, DateOnly? ToDate, Guid? ProjectId,
    decimal OpeningBalance, decimal TotalReceivableIncrease, decimal TotalCollections,
    decimal ClosingBalance, PagedResult<ReceivableStatementRow> Rows);

public sealed record ReceivableStatementRow(Guid MovementId, DateOnly Date,
    FinancialMovementKind MovementType, string ReferenceNumber, string Description,
    Guid? ProjectId, string? ProjectCode, string? ProjectName, decimal Increase,
    decimal Decrease, decimal RunningBalance, Guid? CustomerReceivableId,
    Guid? CustomerCollectionId, Guid? FinancialAccountId, string MovementLabel = "",
    Guid? FinancialOpeningEntryId = null);

/// <summary>
/// Project receivable position from customer receivable movements only.
/// </summary>
/// <remarks>
/// An opening customer receivable is an amount already owed before onboarding; it is not a new
/// statutory revenue record, so it is excluded from <see cref="PostedReceivableAmount"/> and
/// <see cref="NetReceivableAmount"/> and reported separately (ADR-010).
/// </remarks>
public sealed record ProjectRevenueSummaryResponse(Guid ProjectId, string ProjectCode,
    string ProjectName, string Currency, decimal PostedReceivableAmount,
    decimal ReversedReceivableAmount, decimal NetReceivableAmount, decimal CollectedAmount,
    decimal OutstandingAmount, int ReceivableCount,
    decimal OpeningCustomerReceivableAmount = 0m, decimal OutstandingCustomerPosition = 0m,
    decimal OpeningCustomerReceivableCollectedAmount = 0m);
