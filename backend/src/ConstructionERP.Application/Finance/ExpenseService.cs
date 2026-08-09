using ConstructionERP.Application.Common;
using ConstructionERP.Application.Parties;
using ConstructionERP.Application.Projects;
using ConstructionERP.Domain.Finance;
using ConstructionERP.Domain.Parties;

namespace ConstructionERP.Application.Finance;

/// <summary>
/// The Expenses use cases: draft write, post, reverse, read and search.
/// </summary>
public sealed class ExpenseService(
    IExpenseRepository expenses,
    IPartyRepository parties,
    IProjectRepository projects,
    ISupplierPaymentRepository payments,
    TimeProvider timeProvider)
{
    public Task<PagedResult<ExpenseResponse>> SearchAsync(
        ExpenseListQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        return expenses.SearchAsync(
            new ExpenseSearchCriteria(
                query.Search,
                query.SupplierPartyId,
                query.ProjectId,
                query.Status,
                query.FromDate,
                query.ToDate,
                Pagination.From(query.Page, query.PageSize)),
            cancellationToken);
    }

    public async Task<OperationResult<ExpenseResponse>> GetAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var expense = await expenses.FindResponseAsync(id, cancellationToken);

        return expense is null
            ? OperationResult.Failure<ExpenseResponse>(NotFound(id))
            : OperationResult.Success(expense);
    }

    public async Task<OperationResult<ExpenseResponse>> CreateAsync(
        ExpenseWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var references = await ResolveReferencesAsync(request, cancellationToken);

        if (references.Error is { } error)
        {
            return OperationResult.Failure<ExpenseResponse>(error);
        }

        var utcNow = timeProvider.GetUtcNow().UtcDateTime;
        var id = Guid.CreateVersion7();
        var expenseNumber = Expense.GenerateExpenseNumber(utcNow, id);

        // Extremely unlikely with a version-7 Guid fragment; still refuse rather than collide.
        if (await expenses.ExpenseNumberExistsAsync(expenseNumber, cancellationToken))
        {
            return OperationResult.Failure<ExpenseResponse>(OperationError.Conflict(
                "Duplicate expense number.",
                $"The generated expense number '{expenseNumber}' is already in use."));
        }

        var expense = Expense.CreateDraft(id, DetailsOf(request), expenseNumber, utcNow);

        expenses.Add(expense);

        await expenses.SaveChangesAsync(cancellationToken);

        return OperationResult.Success(await MustLoadResponseAsync(expense.Id, cancellationToken));
    }

    public async Task<OperationResult<ExpenseResponse>> UpdateAsync(
        Guid id,
        ExpenseWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var expense = await expenses.FindAsync(id, cancellationToken);

        if (expense is null)
        {
            return OperationResult.Failure<ExpenseResponse>(NotFound(id));
        }

        if (expense.IsInventoryOwned)
        {
            return OperationResult.Failure<ExpenseResponse>(OperationError.Conflict(
                "Satın alma gideri değiştirilemez.",
                "Mal kabulünden üretilen gider yalnızca mal kabulü üzerinden yönetilebilir.",
                "purchase_receipt_owned_expense"));
        }

        if (expense.Status != ExpenseStatus.Draft)
        {
            return OperationResult.Failure<ExpenseResponse>(OperationError.Conflict(
                "Expense is not a draft.",
                "Only a draft expense can be modified."));
        }

        var references = await ResolveReferencesAsync(request, cancellationToken);

        if (references.Error is { } error)
        {
            return OperationResult.Failure<ExpenseResponse>(error);
        }

        expense.Update(DetailsOf(request), timeProvider.GetUtcNow().UtcDateTime);

        await expenses.SaveChangesAsync(cancellationToken);

        return OperationResult.Success(await MustLoadResponseAsync(id, cancellationToken));
    }

    public async Task<OperationResult<ExpenseResponse>> PostAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var expense = await expenses.FindAsync(id, cancellationToken);

        if (expense is null)
        {
            return OperationResult.Failure<ExpenseResponse>(NotFound(id));
        }

        if (expense.Status != ExpenseStatus.Draft)
        {
            return OperationResult.Failure<ExpenseResponse>(OperationError.Conflict(
                "Expense cannot be posted.",
                "Only a draft expense can be posted."));
        }

        // Re-check references at post time so an archived supplier cannot slip through a stale draft.
        var references = await ResolveStoredReferencesAsync(expense, cancellationToken);

        if (references.Error is { } error)
        {
            return OperationResult.Failure<ExpenseResponse>(error);
        }

        var utcNow = timeProvider.GetUtcNow().UtcDateTime;

        expense.Post(utcNow);

        var movement = FinancialMovement.ForPostedExpense(expense, utcNow);

        await expenses.SavePostAsync(expense, movement, cancellationToken);

        return OperationResult.Success(await MustLoadResponseAsync(id, cancellationToken));
    }

    public async Task<OperationResult<ExpenseResponse>> ReverseAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var expense = await expenses.FindAsync(id, cancellationToken);

        if (expense is null)
        {
            return OperationResult.Failure<ExpenseResponse>(NotFound(id));
        }

        if (expense.IsInventoryOwned)
        {
            return OperationResult.Failure<ExpenseResponse>(OperationError.Conflict(
                "Satın alma gideri ters çevrilemez.",
                "Mal kabulünden üretilen gider yalnızca mal kabulü üzerinden ters çevrilebilir.",
                "purchase_receipt_owned_expense"));
        }

        if (expense.Status == ExpenseStatus.Draft)
        {
            return OperationResult.Failure<ExpenseResponse>(OperationError.Conflict(
                "Expense cannot be reversed.",
                "A draft expense cannot be reversed."));
        }

        if (expense.Status == ExpenseStatus.Reversed)
        {
            return OperationResult.Failure<ExpenseResponse>(OperationError.Conflict(
                "Already reversed.",
                "This expense has already been reversed."));
        }

        if (expense.ReversalOfExpenseId is not null)
        {
            return OperationResult.Failure<ExpenseResponse>(OperationError.Conflict(
                "Expense cannot be reversed.",
                "A reversal counter-record cannot itself be reversed."));
        }

        if (expense.Status != ExpenseStatus.Posted)
        {
            return OperationResult.Failure<ExpenseResponse>(OperationError.Conflict(
                "Expense cannot be reversed.",
                "Only a posted expense can be reversed."));
        }

        // Posted payments have already reduced liability. Reverse those first so the expense
        // reversal restores the original unpaid liability without inventing a net credit.
        //
        // This is the fast path against an unlocked snapshot; SaveReversalAsync runs the same
        // rule again under FOR UPDATE, which is what actually decides (ADR-008).
        var postedPaymentAmount = await payments.SumPostedPaymentAmountAsync(
            id,
            excludingPaymentId: null,
            cancellationToken);

        if (postedPaymentAmount > 0m)
        {
            return OperationResult.Failure<ExpenseResponse>(OperationError.Conflict(
                "Expense has active payments.",
                "This expense has posted supplier payments. Reverse those payments before "
                + "reversing the expense. Draft payments do not block reversal."));
        }

        var utcNow = timeProvider.GetUtcNow().UtcDateTime;

        expense.MarkReversed(utcNow);

        var reversalId = Guid.CreateVersion7();
        var reversalNumber = Expense.GenerateExpenseNumber(utcNow, reversalId);

        if (await expenses.ExpenseNumberExistsAsync(reversalNumber, cancellationToken))
        {
            return OperationResult.Failure<ExpenseResponse>(OperationError.Conflict(
                "Duplicate expense number.",
                $"The generated expense number '{reversalNumber}' is already in use."));
        }

        var reversal = Expense.CreateReversal(reversalId, expense, reversalNumber, utcNow);
        var movement = FinancialMovement.ForReversedExpense(expense, reversal, utcNow);

        try
        {
            await expenses.SaveReversalAsync(expense, reversal, movement, cancellationToken);
        }
        catch (InvalidOperationException exception)
        {
            // The repository re-checked the lifecycle and the active payments under a row lock
            // and refused. A loser of that race gets the same 409 the fast path returns.
            return OperationResult.Failure<ExpenseResponse>(OperationError.Conflict(
                "Expense cannot be reversed.",
                exception.Message));
        }

        return OperationResult.Success(await MustLoadResponseAsync(id, cancellationToken));
    }

    private async Task<(OperationError? Error, string? SupplierName, string? ProjectCode, string? ProjectName)>
        ResolveReferencesAsync(ExpenseWriteRequest request, CancellationToken cancellationToken)
    {
        var supplier = await parties.FindAsync(request.SupplierPartyId!.Value, cancellationToken);

        if (supplier is null)
        {
            return (
                OperationError.Invalid("supplierPartyId", "The selected supplier does not exist."),
                null,
                null,
                null);
        }

        if (!supplier.IsAssignable)
        {
            return (
                OperationError.Invalid(
                    "supplierPartyId",
                    "The selected supplier is archived and cannot be used on an expense."),
                null,
                null,
                null);
        }

        if (!supplier.HasRole(PartyRole.Supplier) && !supplier.HasRole(PartyRole.Subcontractor))
        {
            return (
                OperationError.Invalid(
                    "supplierPartyId",
                    "The selected party must have the Supplier or Subcontractor role."),
                null,
                null,
                null);
        }

        if (request.ProjectId is not { } projectId)
        {
            return (null, supplier.DisplayName, null, null);
        }

        var project = await projects.FindAsync(projectId, cancellationToken);

        if (project is null)
        {
            return (
                OperationError.Invalid("projectId", "The selected project does not exist."),
                null,
                null,
                null);
        }

        if (project.IsArchived)
        {
            return (
                OperationError.Invalid(
                    "projectId",
                    "The selected project is archived and cannot be used on an expense."),
                null,
                null,
                null);
        }

        return (null, supplier.DisplayName, project.Code, project.Name);
    }

    private async Task<(OperationError? Error, string? SupplierName, string? ProjectCode, string? ProjectName)>
        ResolveStoredReferencesAsync(Expense expense, CancellationToken cancellationToken)
    {
        var request = new ExpenseWriteRequest(
            expense.SupplierPartyId,
            expense.ProjectId,
            expense.ExpenseDate,
            expense.Description,
            expense.Amount,
            expense.Currency);

        return await ResolveReferencesAsync(request, cancellationToken);
    }

    private async Task<ExpenseResponse> MustLoadResponseAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var response = await expenses.FindResponseAsync(id, cancellationToken);

        return response
               ?? throw new InvalidOperationException(
                   $"Expense {id} was written but could not be reloaded.");
    }

    private static ExpenseDetails DetailsOf(ExpenseWriteRequest request) =>
        new(
            request.SupplierPartyId!.Value,
            request.ProjectId,
            request.ExpenseDate!.Value,
            request.Description,
            request.Amount!.Value,
            request.Currency);

    private static OperationError NotFound(Guid id) =>
        OperationError.NotFound($"No expense exists with identifier {id}.");
}
