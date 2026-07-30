using ConstructionERP.Api.Validation;
using ConstructionERP.Application.Finance;
using ConstructionERP.Application.Security;

namespace ConstructionERP.Api.Finance;

/// <summary>
/// Supplier payment HTTP surface. No DELETE — posted payments are reversed.
/// </summary>
public static class SupplierPaymentEndpoints
{
    public static IEndpointRouteBuilder MapSupplierPaymentEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var group = endpoints.MapGroup("/api/payments").WithTags("Payments");

        group.MapGet(string.Empty, ListAsync)
            .RequireAuthorization(Permissions.Finance.Payments.Read)
            .WithName("ListPayments")
            .WithSummary("Searches supplier payments.");

        group.MapGet("/{id:guid}", GetAsync)
            .RequireAuthorization(Permissions.Finance.Payments.Read)
            .WithName("GetPayment")
            .WithSummary("Reads a single supplier payment.");

        group.MapPost(string.Empty, CreateAsync)
            .RequireAuthorization(Permissions.Finance.Payments.Create)
            .WithValidation<SupplierPaymentWriteRequest>()
            .WithName("CreatePayment")
            .WithSummary("Creates a draft supplier payment against a posted expense.");

        group.MapPut("/{id:guid}", UpdateAsync)
            .RequireAuthorization(Permissions.Finance.Payments.Update)
            .WithValidation<SupplierPaymentWriteRequest>()
            .WithName("UpdatePayment")
            .WithSummary("Replaces a draft supplier payment.");

        group.MapPost("/{id:guid}/post", PostAsync)
            .RequireAuthorization(Permissions.Finance.Payments.Post)
            .WithName("PostPayment")
            .WithSummary("Posts a draft payment and appends a settlement movement.");

        group.MapPost("/{id:guid}/reverse", ReverseAsync)
            .RequireAuthorization(Permissions.Finance.Payments.Reverse)
            .WithName("ReversePayment")
            .WithSummary("Reverses a posted payment by creating an immutable counter-record.");

        return endpoints;
    }

    private static async Task<IResult> ListAsync(
        [AsParameters] SupplierPaymentListQuery query,
        SupplierPaymentService payments,
        CancellationToken cancellationToken) =>
        Results.Ok(await payments.SearchAsync(query, cancellationToken));

    private static async Task<IResult> GetAsync(
        Guid id,
        SupplierPaymentService payments,
        CancellationToken cancellationToken) =>
        (await payments.GetAsync(id, cancellationToken)).ToOkResult();

    private static async Task<IResult> CreateAsync(
        SupplierPaymentWriteRequest request,
        SupplierPaymentService payments,
        CancellationToken cancellationToken) =>
        (await payments.CreateAsync(request, cancellationToken))
            .ToHttpResult(payment => Results.Created($"/api/payments/{payment.Id}", payment));

    private static async Task<IResult> UpdateAsync(
        Guid id,
        SupplierPaymentWriteRequest request,
        SupplierPaymentService payments,
        CancellationToken cancellationToken) =>
        (await payments.UpdateAsync(id, request, cancellationToken)).ToOkResult();

    private static async Task<IResult> PostAsync(
        Guid id,
        SupplierPaymentService payments,
        CancellationToken cancellationToken) =>
        (await payments.PostAsync(id, cancellationToken)).ToOkResult();

    private static async Task<IResult> ReverseAsync(
        Guid id,
        SupplierPaymentService payments,
        CancellationToken cancellationToken) =>
        (await payments.ReverseAsync(id, cancellationToken)).ToOkResult();
}
