using ConstructionERP.Application.Common;

namespace ConstructionERP.Api.Validation;

/// <summary>
/// Turns an Application-layer <see cref="OperationResult{TValue}"/> into an HTTP response.
/// </summary>
/// <remarks>
/// This is the only place that decides which status code a business outcome maps to, so the
/// answer is the same on every endpoint: 400 for a rule the caller can fix in the request,
/// 404 for a record that does not exist, 409 for a clash with the stored state. Every failure
/// is an RFC 9457 problem document.
/// </remarks>
internal static class OperationResultExtensions
{
    public static IResult ToHttpResult<TValue>(
        this OperationResult<TValue> result,
        Func<TValue, IResult> onSuccess)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(onSuccess);

        if (result.Succeeded)
        {
            return onSuccess(result.Value);
        }

        var error = result.Error!;
        Dictionary<string, object?>? extensions = error.Code is null
            ? null
            : new(StringComparer.Ordinal) { ["code"] = error.Code };

        return error.Kind switch
        {
            OperationErrorKind.NotFound => Results.Problem(
                title: error.Title,
                detail: error.Detail,
                statusCode: StatusCodes.Status404NotFound,
                extensions: extensions),

            OperationErrorKind.Conflict => Results.Problem(
                title: error.Title,
                detail: error.Detail,
                statusCode: StatusCodes.Status409Conflict,
                extensions: extensions),

            OperationErrorKind.Validation => error.ValidationErrors is { Count: > 0 } errors
                ? Results.ValidationProblem(
                    errors.ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.Ordinal),
                    detail: error.Detail,
                    extensions: extensions)
                : Results.Problem(
                    title: error.Title,
                    detail: error.Detail,
                    statusCode: StatusCodes.Status400BadRequest,
                    extensions: extensions),

            _ => throw new ArgumentOutOfRangeException(
                nameof(result),
                error.Kind,
                "Unhandled operation error kind."),
        };
    }

    /// <summary>Maps a successful result to <c>200 OK</c> with the value as the body.</summary>
    public static IResult ToOkResult<TValue>(this OperationResult<TValue> result) =>
        result.ToHttpResult(Results.Ok);
}
