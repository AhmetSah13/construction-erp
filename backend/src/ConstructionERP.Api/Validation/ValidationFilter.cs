using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ConstructionERP.Api.Validation;

/// <summary>
/// Runs the FluentValidation validator for a request body before the endpoint handler.
/// </summary>
/// <remarks>
/// Applied per endpoint rather than globally, so that reading an endpoint tells you what it
/// validates. A failed validation becomes an RFC 9457 <c>ValidationProblemDetails</c>
/// response, the same shape ASP.NET Core produces for model-state errors, which is what the
/// React client already knows how to read.
/// </remarks>
internal sealed class ValidationFilter<TRequest>(IValidator<TRequest> validator) : IEndpointFilter
    where TRequest : class
{
    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);

        var request = context.Arguments.OfType<TRequest>().FirstOrDefault();

        if (request is null)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                ["request"] = ["A request body is required."],
            });
        }

        var result = await validator.ValidateAsync(request, context.HttpContext.RequestAborted);

        if (result.IsValid)
        {
            return await next(context);
        }

        return TypedResults.ValidationProblem(
            result.Errors
                .GroupBy(failure => ToJsonPropertyName(failure.PropertyName), StringComparer.Ordinal)
                .ToDictionary(
                    group => group.Key,
                    group => group.Select(failure => failure.ErrorMessage).Distinct(StringComparer.Ordinal).ToArray(),
                    StringComparer.Ordinal));
    }

    /// <summary>
    /// Turns FluentValidation's CLR property name into the name the client sees. The JSON
    /// serializer is configured for camelCase, so an error key must be camelCase too or the
    /// form cannot attach the message to its field.
    /// </summary>
    private static string ToJsonPropertyName(string propertyName) =>
        string.IsNullOrEmpty(propertyName)
            ? propertyName
            : string.Join(
                '.',
                propertyName
                    .Split('.')
                    .Select(static segment => segment.Length == 0
                        ? segment
                        : char.ToLowerInvariant(segment[0]) + segment[1..]));
}

internal static class ValidationFilterExtensions
{
    /// <summary>Validates the <typeparamref name="TRequest"/> body of this endpoint.</summary>
    public static RouteHandlerBuilder WithValidation<TRequest>(this RouteHandlerBuilder builder)
        where TRequest : class =>
        builder.AddEndpointFilter<ValidationFilter<TRequest>>();
}
