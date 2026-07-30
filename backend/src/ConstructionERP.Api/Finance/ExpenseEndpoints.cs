using ConstructionERP.Api.Validation;
using ConstructionERP.Application.Finance;
using ConstructionERP.Application.Security;

namespace ConstructionERP.Api.Finance;

/// <summary>
/// The Expenses HTTP surface.
/// </summary>
/// <remarks>
/// There is no <c>DELETE</c>. Posted financial records are corrected by reversal
/// (CLAUDE.md rules 16–17).
/// </remarks>
public static class ExpenseEndpoints
{
    public static IEndpointRouteBuilder MapExpenseEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var group = endpoints.MapGroup("/api/expenses").WithTags("Expenses");

        group.MapGet(string.Empty, ListAsync)
            .RequireAuthorization(Permissions.Finance.Expenses.Read)
            .WithName("ListExpenses")
            .WithSummary("Searches expenses with optional supplier, project, status and date filters.");

        group.MapGet("/{id:guid}", GetAsync)
            .RequireAuthorization(Permissions.Finance.Expenses.Read)
            .WithName("GetExpense")
            .WithSummary("Reads a single expense.");

        group.MapPost(string.Empty, CreateAsync)
            .RequireAuthorization(Permissions.Finance.Expenses.Create)
            .WithValidation<ExpenseWriteRequest>()
            .WithName("CreateExpense")
            .WithSummary("Creates a draft expense.");

        group.MapPut("/{id:guid}", UpdateAsync)
            .RequireAuthorization(Permissions.Finance.Expenses.Update)
            .WithValidation<ExpenseWriteRequest>()
            .WithName("UpdateExpense")
            .WithSummary("Replaces a draft expense. Posted and reversed expenses are refused.");

        group.MapPost("/{id:guid}/post", PostAsync)
            .RequireAuthorization(Permissions.Finance.Expenses.Post)
            .WithName("PostExpense")
            .WithSummary("Posts a draft expense and appends a supplier-liability movement.");

        group.MapPost("/{id:guid}/reverse", ReverseAsync)
            .RequireAuthorization(Permissions.Finance.Expenses.Reverse)
            .WithName("ReverseExpense")
            .WithSummary("Reverses a posted expense by creating an immutable counter-record.");

        group.MapGet("/{id:guid}/settlement-summary", SettlementSummaryAsync)
            .RequireAuthorization(Permissions.Finance.Expenses.Read)
            .WithName("GetExpenseSettlementSummary")
            .WithSummary(
                "Returns derived payment totals for an expense. Values are not stored on the expense.");

        return endpoints;
    }

    private static async Task<IResult> ListAsync(
        [AsParameters] ExpenseListQuery query,
        ExpenseService expenses,
        CancellationToken cancellationToken) =>
        Results.Ok(await expenses.SearchAsync(query, cancellationToken));

    private static async Task<IResult> GetAsync(
        Guid id,
        ExpenseService expenses,
        CancellationToken cancellationToken) =>
        (await expenses.GetAsync(id, cancellationToken)).ToOkResult();

    private static async Task<IResult> CreateAsync(
        ExpenseWriteRequest request,
        ExpenseService expenses,
        CancellationToken cancellationToken) =>
        (await expenses.CreateAsync(request, cancellationToken))
            .ToHttpResult(expense => Results.Created($"/api/expenses/{expense.Id}", expense));

    private static async Task<IResult> UpdateAsync(
        Guid id,
        ExpenseWriteRequest request,
        ExpenseService expenses,
        CancellationToken cancellationToken) =>
        (await expenses.UpdateAsync(id, request, cancellationToken)).ToOkResult();

    private static async Task<IResult> PostAsync(
        Guid id,
        ExpenseService expenses,
        CancellationToken cancellationToken) =>
        (await expenses.PostAsync(id, cancellationToken)).ToOkResult();

    private static async Task<IResult> ReverseAsync(
        Guid id,
        ExpenseService expenses,
        CancellationToken cancellationToken) =>
        (await expenses.ReverseAsync(id, cancellationToken)).ToOkResult();

    private static async Task<IResult> SettlementSummaryAsync(
        Guid id,
        SupplierPaymentService payments,
        CancellationToken cancellationToken) =>
        (await payments.GetSettlementSummaryAsync(id, cancellationToken)).ToOkResult();
}
