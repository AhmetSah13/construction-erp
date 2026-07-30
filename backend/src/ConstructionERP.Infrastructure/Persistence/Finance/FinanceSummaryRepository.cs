using ConstructionERP.Application.Common;
using ConstructionERP.Application.Finance;
using ConstructionERP.Domain.Finance;
using Microsoft.EntityFrameworkCore;

namespace ConstructionERP.Infrastructure.Persistence.Finance;

/// <summary>
/// Database-side aggregations and paginated statement rows over FinancialMovements.
/// </summary>
public sealed class FinanceSummaryRepository(ConstructionErpDbContext dbContext) : IFinanceSummaryRepository
{
    public async Task<PartyStatementResponse?> GetPartyStatementAsync(
        Guid partyId,
        PartyStatementQuery query,
        CancellationToken cancellationToken = default)
    {
        var party = await dbContext.Parties
            .AsNoTracking()
            .Where(item => item.Id == partyId)
            .Select(item => new { item.Id, item.DisplayName })
            .FirstOrDefaultAsync(cancellationToken);

        if (party is null)
        {
            return null;
        }

        var pagination = Pagination.From(query.Page, query.PageSize);
        var currency = Currencies.Try;

        var partyMovements = dbContext.FinancialMovements.AsNoTracking()
            .Where(movement => movement.PartyId == partyId
                && movement.PositionType == FinancialPositionType.Payable);

        if (query.ProjectId is { } projectId)
        {
            partyMovements = partyMovements.Where(movement => movement.ProjectId == projectId);
        }

        // Opening: everything strictly before the from-date (or zero when no from-date).
        var openingBalance = 0m;

        if (query.FromDate is { } fromDate)
        {
            openingBalance = await partyMovements
                .Where(movement => movement.ValueDate < fromDate)
                .SumAsync(movement => (decimal?)movement.SignedAmount, cancellationToken) ?? 0m;
        }

        var period = partyMovements;

        if (query.FromDate is { } periodFrom)
        {
            period = period.Where(movement => movement.ValueDate >= periodFrom);
        }

        if (query.ToDate is { } periodTo)
        {
            period = period.Where(movement => movement.ValueDate <= periodTo);
        }

        var periodTotals = await period
            .GroupBy(_ => 1)
            .Select(group => new
            {
                TotalDebit = group.Sum(movement =>
                    movement.SignedAmount > 0m ? movement.SignedAmount : 0m),
                TotalCredit = group.Sum(movement =>
                    movement.SignedAmount < 0m ? -movement.SignedAmount : 0m),
                Net = group.Sum(movement => movement.SignedAmount),
                Count = group.Count(),
            })
            .FirstOrDefaultAsync(cancellationToken);

        var totalDebit = periodTotals?.TotalDebit ?? 0m;
        var totalCredit = periodTotals?.TotalCredit ?? 0m;
        var periodNet = periodTotals?.Net ?? 0m;
        var totalCount = periodTotals?.Count ?? 0;
        var closingBalance = openingBalance + periodNet;

        var ordered = period
            .OrderBy(movement => movement.ValueDate)
            .ThenBy(movement => movement.RecordedAtUtc)
            .ThenBy(movement => movement.Id);

        var pageOpening = openingBalance;

        if (pagination.Skip > 0)
        {
            pageOpening += await ordered
                .Take(pagination.Skip)
                .SumAsync(movement => (decimal?)movement.SignedAmount, cancellationToken) ?? 0m;
        }

        var pageIds = await ordered
            .Skip(pagination.Skip)
            .Take(pagination.PageSize)
            .Select(movement => movement.Id)
            .ToListAsync(cancellationToken);

        var pageRows = await (
            from movement in dbContext.FinancialMovements.AsNoTracking()
            where pageIds.Contains(movement.Id)
            join expense in dbContext.Expenses.AsNoTracking()
                on movement.ExpenseId equals expense.Id
            join payment in dbContext.SupplierPayments.AsNoTracking()
                on movement.PaymentId equals payment.Id into payments
            from payment in payments.DefaultIfEmpty()
            join project in dbContext.Projects.AsNoTracking()
                on movement.ProjectId equals project.Id into projects
            from project in projects.DefaultIfEmpty()
            select new
            {
                movement.Id,
                movement.ValueDate,
                movement.RecordedAtUtc,
                movement.Kind,
                movement.SignedAmount,
                movement.Description,
                movement.ProjectId,
                ProjectCode = project != null ? project.Code : null,
                ProjectName = project != null ? project.Name : null,
                ExpenseNumber = expense.ExpenseNumber,
                PaymentNumber = payment != null ? payment.PaymentNumber : null,
            })
            .ToListAsync(cancellationToken);

        var orderedPage = pageRows
            .OrderBy(row => row.ValueDate)
            .ThenBy(row => row.RecordedAtUtc)
            .ThenBy(row => row.Id)
            .ToList();

        var running = pageOpening;
        var rows = new List<PartyStatementRow>(orderedPage.Count);

        foreach (var row in orderedPage)
        {
            running += row.SignedAmount;
            var debit = row.SignedAmount > 0m ? row.SignedAmount : 0m;
            var credit = row.SignedAmount < 0m ? -row.SignedAmount : 0m;
            var reference = IsPaymentKind(row.Kind)
                ? row.PaymentNumber ?? row.ExpenseNumber
                : row.ExpenseNumber;

            rows.Add(new PartyStatementRow(
                row.Id,
                row.ValueDate,
                row.Kind,
                reference,
                row.Description,
                row.ProjectId,
                row.ProjectCode,
                row.ProjectName,
                debit,
                credit,
                running));
        }

        return new PartyStatementResponse(
            party.Id,
            party.DisplayName,
            currency,
            query.FromDate,
            query.ToDate,
            query.ProjectId,
            openingBalance,
            totalDebit,
            totalCredit,
            closingBalance,
            new PagedResult<PartyStatementRow>(rows, pagination.Page, pagination.PageSize, totalCount));
    }

    public async Task<ProjectCostSummaryResponse?> GetProjectCostSummaryAsync(
        Guid projectId,
        ProjectCostSummaryQuery query,
        CancellationToken cancellationToken = default)
    {
        var project = await dbContext.Projects
            .AsNoTracking()
            .Where(item => item.Id == projectId)
            .Select(item => new { item.Id, item.Code, item.Name })
            .FirstOrDefaultAsync(cancellationToken);

        if (project is null)
        {
            return null;
        }

        var movements = dbContext.FinancialMovements.AsNoTracking()
            .Where(movement => movement.ProjectId == projectId
                && movement.PositionType == FinancialPositionType.Payable);

        if (query.FromDate is { } fromDate)
        {
            movements = movements.Where(movement => movement.ValueDate >= fromDate);
        }

        if (query.ToDate is { } toDate)
        {
            movements = movements.Where(movement => movement.ValueDate <= toDate);
        }

        var totals = await movements
            .GroupBy(_ => 1)
            .Select(group => new
            {
                PostedExpenseAmount = group
                    .Where(movement => movement.Kind == FinancialMovementKind.SupplierExpenseLiability)
                    .Sum(movement => movement.SignedAmount),
                ReversedExpenseAmount = group
                    .Where(movement =>
                        movement.Kind == FinancialMovementKind.SupplierExpenseLiabilityReversal)
                    .Sum(movement => -movement.SignedAmount),
                NetProjectCost = group
                    .Where(movement =>
                        movement.Kind == FinancialMovementKind.SupplierExpenseLiability
                        || movement.Kind == FinancialMovementKind.SupplierExpenseLiabilityReversal)
                    .Sum(movement => movement.SignedAmount),
                SupplierPaymentAmount = group
                    .Where(movement =>
                        movement.Kind == FinancialMovementKind.SupplierPaymentSettlement)
                    .Sum(movement => -movement.SignedAmount)
                    - group
                        .Where(movement =>
                            movement.Kind == FinancialMovementKind.SupplierPaymentSettlementReversal)
                        .Sum(movement => movement.SignedAmount),
                PostedExpenseCount = group.Count(movement =>
                    movement.Kind == FinancialMovementKind.SupplierExpenseLiability),
            })
            .FirstOrDefaultAsync(cancellationToken);

        IReadOnlyList<ProjectCostMonthlyBreakdown> breakdown = [];

        if (query.IncludeMonthlyBreakdown)
        {
            // Group in memory: EF cannot reliably translate DateOnly.Year/Month for PostgreSQL
            // grouping, and breakdown is an optional, typically date-scoped report.
            var lean = await movements
                .Select(movement => new { movement.ValueDate, movement.Kind, movement.SignedAmount })
                .ToListAsync(cancellationToken);

            breakdown = lean
                .GroupBy(movement => (movement.ValueDate.Year, movement.ValueDate.Month))
                .OrderBy(group => group.Key.Year)
                .ThenBy(group => group.Key.Month)
                .Select(group => new ProjectCostMonthlyBreakdown(
                    group.Key.Year,
                    group.Key.Month,
                    group
                        .Where(movement => movement.Kind == FinancialMovementKind.SupplierExpenseLiability)
                        .Sum(movement => movement.SignedAmount),
                    group
                        .Where(movement =>
                            movement.Kind == FinancialMovementKind.SupplierExpenseLiabilityReversal)
                        .Sum(movement => -movement.SignedAmount),
                    group
                        .Where(movement =>
                            movement.Kind == FinancialMovementKind.SupplierExpenseLiability
                            || movement.Kind == FinancialMovementKind.SupplierExpenseLiabilityReversal)
                        .Sum(movement => movement.SignedAmount),
                    group
                        .Where(movement =>
                            movement.Kind == FinancialMovementKind.SupplierPaymentSettlement)
                        .Sum(movement => -movement.SignedAmount)
                        - group
                            .Where(movement =>
                                movement.Kind
                                == FinancialMovementKind.SupplierPaymentSettlementReversal)
                            .Sum(movement => movement.SignedAmount)))
                .ToList();
        }

        return new ProjectCostSummaryResponse(
            project.Id,
            project.Code,
            project.Name,
            Currencies.Try,
            query.FromDate,
            query.ToDate,
            totals?.PostedExpenseAmount ?? 0m,
            totals?.ReversedExpenseAmount ?? 0m,
            totals?.NetProjectCost ?? 0m,
            totals?.SupplierPaymentAmount ?? 0m,
            totals?.PostedExpenseCount ?? 0,
            breakdown);
    }

    public async Task<FinancialAccountSummaryResponse?> GetFinancialAccountSummaryAsync(
        Guid accountId,
        CancellationToken cancellationToken = default)
    {
        var account = await dbContext.FinancialAccounts
            .AsNoTracking()
            .Where(item => item.Id == accountId)
            .Select(item => new { item.Id, item.Code, item.Name, item.Currency })
            .FirstOrDefaultAsync(cancellationToken);

        if (account is null)
        {
            return null;
        }

        var totals = await dbContext.FinancialMovements.AsNoTracking()
            .Where(movement => movement.FinancialAccountId == accountId)
            .GroupBy(_ => 1)
            .Select(group => new
            {
                TotalInflow = group
                    .Where(movement => movement.Kind == FinancialMovementKind.CustomerCollectionSettlement)
                    .Sum(movement => -movement.SignedAmount),
                TotalReversedInflow = group
                    .Where(movement => movement.Kind == FinancialMovementKind.CustomerCollectionSettlementReversal)
                    .Sum(movement => movement.SignedAmount),
                TotalOutflow = group
                    .Where(movement => movement.Kind == FinancialMovementKind.SupplierPaymentSettlement)
                    .Sum(movement => -movement.SignedAmount),
                TotalReversedOutflow = group
                    .Where(movement =>
                        movement.Kind == FinancialMovementKind.SupplierPaymentSettlementReversal)
                    .Sum(movement => movement.SignedAmount),
                NetMovementAmount = group.Sum(movement =>
                    movement.Kind == FinancialMovementKind.CustomerCollectionSettlement
                        ? -movement.SignedAmount
                        : movement.Kind == FinancialMovementKind.CustomerCollectionSettlementReversal
                            ? -movement.SignedAmount
                            : movement.SignedAmount),
            })
            .FirstOrDefaultAsync(cancellationToken);

        return new FinancialAccountSummaryResponse(
            account.Id,
            account.Code,
            account.Name,
            account.Currency,
            totals?.TotalInflow ?? 0m,
            totals?.TotalReversedInflow ?? 0m,
            totals?.TotalOutflow ?? 0m,
            totals?.TotalReversedOutflow ?? 0m,
            totals?.NetMovementAmount ?? 0m);
    }

    public async Task<FinancialAccountMovementListResponse?> GetFinancialAccountMovementsAsync(
        Guid accountId,
        FinancialAccountMovementListQuery query,
        CancellationToken cancellationToken = default)
    {
        var account = await dbContext.FinancialAccounts
            .AsNoTracking()
            .Where(item => item.Id == accountId)
            .Select(item => new { item.Id, item.Currency })
            .FirstOrDefaultAsync(cancellationToken);

        if (account is null)
        {
            return null;
        }

        var pagination = Pagination.From(query.Page, query.PageSize);

        var movements = dbContext.FinancialMovements.AsNoTracking()
            .Where(movement => movement.FinancialAccountId == accountId);

        if (query.FromDate is { } fromDate)
        {
            movements = movements.Where(movement => movement.ValueDate >= fromDate);
        }

        if (query.ToDate is { } toDate)
        {
            movements = movements.Where(movement => movement.ValueDate <= toDate);
        }

        var totalCount = await movements.CountAsync(cancellationToken);

        var rows = await (
            from movement in movements
            join expense in dbContext.Expenses.AsNoTracking()
                on movement.ExpenseId equals expense.Id into expenses
            from expense in expenses.DefaultIfEmpty()
            join payment in dbContext.SupplierPayments.AsNoTracking()
                on movement.PaymentId equals payment.Id into payments
            from payment in payments.DefaultIfEmpty()
            join receivable in dbContext.CustomerReceivables.AsNoTracking()
                on movement.CustomerReceivableId equals receivable.Id into receivables
            from receivable in receivables.DefaultIfEmpty()
            join collection in dbContext.CustomerCollections.AsNoTracking()
                on movement.CustomerCollectionId equals collection.Id into collections
            from collection in collections.DefaultIfEmpty()
            join party in dbContext.Parties.AsNoTracking()
                on movement.PartyId equals party.Id
            orderby movement.ValueDate descending, movement.RecordedAtUtc descending, movement.Id descending
            select new FinancialAccountMovementRow(
                movement.Id,
                movement.ValueDate,
                movement.Kind,
                collection != null ? collection.CollectionNumber
                    : payment != null ? payment.PaymentNumber
                    : receivable != null ? receivable.ReceivableNumber
                    : expense != null ? expense.ExpenseNumber : string.Empty,
                movement.Description,
                movement.PartyId,
                party.DisplayName,
                movement.ExpenseId,
                expense != null ? expense.ExpenseNumber : null,
                movement.PaymentId,
                movement.CustomerReceivableId,
                movement.CustomerCollectionId,
                movement.SignedAmount,
                movement.Kind == FinancialMovementKind.CustomerCollectionSettlement
                    ? -movement.SignedAmount : 0m,
                movement.Kind == FinancialMovementKind.CustomerCollectionSettlementReversal
                    ? movement.SignedAmount : 0m,
                movement.Kind == FinancialMovementKind.SupplierPaymentSettlement
                    ? -movement.SignedAmount
                    : 0m,
                movement.Kind == FinancialMovementKind.SupplierPaymentSettlementReversal
                    ? movement.SignedAmount
                    : 0m))
            .Skip(pagination.Skip)
            .Take(pagination.PageSize)
            .ToListAsync(cancellationToken);

        return new FinancialAccountMovementListResponse(
            account.Id,
            account.Currency,
            query.FromDate,
            query.ToDate,
            new PagedResult<FinancialAccountMovementRow>(
                rows,
                pagination.Page,
                pagination.PageSize,
                totalCount));
    }

    public async Task<ReceivableStatementResponse?> GetReceivableStatementAsync(
        Guid partyId, ReceivableStatementQuery query, CancellationToken cancellationToken = default)
    {
        var party = await dbContext.Parties.AsNoTracking().Where(x => x.Id == partyId)
            .Select(x => new { x.Id, x.DisplayName }).FirstOrDefaultAsync(cancellationToken);
        if (party is null) return null;
        var pagination = Pagination.From(query.Page, query.PageSize);
        var all = dbContext.FinancialMovements.AsNoTracking()
            .Where(x => x.PartyId == partyId && x.PositionType == FinancialPositionType.Receivable);
        if (query.ProjectId is { } projectId) all = all.Where(x => x.ProjectId == projectId);
        var opening = query.FromDate is { } from
            ? await all.Where(x => x.ValueDate < from).SumAsync(x => (decimal?)x.SignedAmount, cancellationToken) ?? 0m
            : 0m;
        var period = all;
        if (query.FromDate is { } periodFrom) period = period.Where(x => x.ValueDate >= periodFrom);
        if (query.ToDate is { } periodTo) period = period.Where(x => x.ValueDate <= periodTo);
        var totals = await period.GroupBy(_ => 1).Select(g => new
        {
            ReceivableIncrease = g
                .Where(x => x.Kind == FinancialMovementKind.CustomerReceivable
                    || x.Kind == FinancialMovementKind.CustomerReceivableReversal)
                .Sum(x => x.SignedAmount),
            Collections = g
                .Where(x => x.Kind == FinancialMovementKind.CustomerCollectionSettlement)
                .Sum(x => -x.SignedAmount)
                - g.Where(x => x.Kind == FinancialMovementKind.CustomerCollectionSettlementReversal)
                    .Sum(x => x.SignedAmount),
            Net = g.Sum(x => x.SignedAmount), Count = g.Count(),
        }).FirstOrDefaultAsync(cancellationToken);
        var ordered = period.OrderBy(x => x.ValueDate).ThenBy(x => x.RecordedAtUtc).ThenBy(x => x.Id);
        var pageOpening = opening;
        if (pagination.Skip > 0) pageOpening += await ordered.Take(pagination.Skip)
            .SumAsync(x => (decimal?)x.SignedAmount, cancellationToken) ?? 0m;
        var ids = await ordered.Skip(pagination.Skip).Take(pagination.PageSize).Select(x => x.Id).ToListAsync(cancellationToken);
        var raw = await (from movement in dbContext.FinancialMovements.AsNoTracking()
            where ids.Contains(movement.Id)
            join receivable in dbContext.CustomerReceivables.AsNoTracking()
                on movement.CustomerReceivableId equals receivable.Id into receivables
            from receivable in receivables.DefaultIfEmpty()
            join collection in dbContext.CustomerCollections.AsNoTracking()
                on movement.CustomerCollectionId equals collection.Id into collections
            from collection in collections.DefaultIfEmpty()
            join project in dbContext.Projects.AsNoTracking()
                on movement.ProjectId equals project.Id into projects
            from project in projects.DefaultIfEmpty()
            select new { movement.Id, movement.ValueDate, movement.RecordedAtUtc, movement.Kind,
                movement.SignedAmount, movement.Description, movement.ProjectId,
                ProjectCode = project != null ? project.Code : null,
                ProjectName = project != null ? project.Name : null,
                ReceivableNumber = receivable != null ? receivable.ReceivableNumber : null,
                CollectionNumber = collection != null ? collection.CollectionNumber : null,
                movement.CustomerReceivableId, movement.CustomerCollectionId, movement.FinancialAccountId })
            .ToListAsync(cancellationToken);
        var running = pageOpening; var rows = new List<ReceivableStatementRow>(raw.Count);
        foreach (var row in raw.OrderBy(x => x.ValueDate).ThenBy(x => x.RecordedAtUtc).ThenBy(x => x.Id))
        {
            running += row.SignedAmount;
            rows.Add(new(row.Id, row.ValueDate, row.Kind,
                row.CollectionNumber ?? row.ReceivableNumber ?? string.Empty, row.Description,
                row.ProjectId, row.ProjectCode, row.ProjectName,
                row.SignedAmount > 0m ? row.SignedAmount : 0m,
                row.SignedAmount < 0m ? -row.SignedAmount : 0m, running,
                row.CustomerReceivableId, row.CustomerCollectionId, row.FinancialAccountId));
        }
        return new(party.Id, party.DisplayName, Currencies.Try, query.FromDate, query.ToDate,
            query.ProjectId, opening, totals?.ReceivableIncrease ?? 0m, totals?.Collections ?? 0m,
            opening + (totals?.Net ?? 0m),
            new(rows, pagination.Page, pagination.PageSize, totals?.Count ?? 0));
    }

    public async Task<ProjectRevenueSummaryResponse?> GetProjectRevenueSummaryAsync(
        Guid projectId, CancellationToken cancellationToken = default)
    {
        var project = await dbContext.Projects.AsNoTracking().Where(x => x.Id == projectId)
            .Select(x => new { x.Id, x.Code, x.Name }).FirstOrDefaultAsync(cancellationToken);
        if (project is null) return null;
        var totals = await dbContext.FinancialMovements.AsNoTracking()
            .Where(x => x.ProjectId == projectId && x.PositionType == FinancialPositionType.Receivable)
            .GroupBy(_ => 1).Select(g => new
            {
                Posted = g.Where(x => x.Kind == FinancialMovementKind.CustomerReceivable).Sum(x => x.SignedAmount),
                Reversed = g.Where(x => x.Kind == FinancialMovementKind.CustomerReceivableReversal).Sum(x => -x.SignedAmount),
                Net = g.Where(x => x.Kind == FinancialMovementKind.CustomerReceivable || x.Kind == FinancialMovementKind.CustomerReceivableReversal).Sum(x => x.SignedAmount),
                Collected = g.Where(x => x.Kind == FinancialMovementKind.CustomerCollectionSettlement).Sum(x => -x.SignedAmount)
                    - g.Where(x => x.Kind == FinancialMovementKind.CustomerCollectionSettlementReversal).Sum(x => x.SignedAmount),
                Count = g.Count(x => x.Kind == FinancialMovementKind.CustomerReceivable),
            }).FirstOrDefaultAsync(cancellationToken);
        var net = totals?.Net ?? 0m; var collected = totals?.Collected ?? 0m;
        return new(project.Id, project.Code, project.Name, Currencies.Try,
            totals?.Posted ?? 0m, totals?.Reversed ?? 0m, net, collected,
            net - collected, totals?.Count ?? 0);
    }

    private static bool IsPaymentKind(FinancialMovementKind kind) =>
        kind is FinancialMovementKind.SupplierPaymentSettlement
            or FinancialMovementKind.SupplierPaymentSettlementReversal;
}
