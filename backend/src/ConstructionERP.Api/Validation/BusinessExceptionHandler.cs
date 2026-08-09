using ConstructionERP.Domain.Common;
using ConstructionERP.Application.Inventory;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;

namespace ConstructionERP.Api.Validation;

/// <summary>
/// Answers business-rule and database-constraint failures with a problem document instead of
/// a bare 500.
/// </summary>
/// <remarks>
/// <para>
/// Reaching this handler is not the normal path. A request is validated by
/// <see cref="ValidationFilter{TRequest}"/> and then checked by the use-case service, so a
/// <see cref="DomainRuleViolationException"/> here means an invariant the entity enforces was
/// not mirrored by the layers in front of it.
/// </para>
/// <para>
/// A <see cref="DbUpdateException"/> is the other half of the same story: the unique project
/// code is enforced by an index as well as by a read-before-write check, and two concurrent
/// requests can both pass the check and only one can pass the index. The loser deserves 409,
/// not 500.
/// </para>
/// <para>
/// Anything else is left alone, so genuine faults keep producing a 500 and, in Development,
/// the developer exception page.
/// </para>
/// </remarks>
internal sealed class BusinessExceptionHandler : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(httpContext);

        var problem = exception switch
        {
            InventoryOperationException inventory => Results.Problem(
                title: inventory.Kind == Application.Common.OperationErrorKind.Validation
                    ? "Geçersiz stok işlemi."
                    : "İşlem gerçekleştirilemedi.",
                detail: inventory.Message,
                statusCode: inventory.Kind == Application.Common.OperationErrorKind.Validation
                    ? StatusCodes.Status400BadRequest
                    : StatusCodes.Status409Conflict,
                extensions: new Dictionary<string, object?> { ["code"] = inventory.Code }),

            ArchivedRecordModificationException archived => Results.Problem(
                title: "Record is archived.",
                detail: archived.Message,
                statusCode: StatusCodes.Status409Conflict),

            DomainRuleViolationException rule => Results.Problem(
                title: "A business rule was violated.",
                detail: rule.Message,
                statusCode: StatusCodes.Status400BadRequest),

            DbUpdateException => Results.Problem(
                title: "The change conflicts with existing data.",
                detail: "Another record already uses one of the values you supplied, or a record "
                        + "you referenced no longer exists. Reload and try again.",
                statusCode: StatusCodes.Status409Conflict),

            _ => null,
        };

        if (problem is null)
        {
            return false;
        }

        await problem.ExecuteAsync(httpContext);

        return true;
    }
}
