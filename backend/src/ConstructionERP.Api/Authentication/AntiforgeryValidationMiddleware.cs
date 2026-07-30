using Microsoft.AspNetCore.Antiforgery;

namespace ConstructionERP.Api.Authentication;

/// <summary>
/// Requires a valid antiforgery token on every state-changing request.
/// </summary>
/// <remarks>
/// The antiforgery middleware that ASP.NET Core adds automatically only validates endpoints
/// that bind form data. This API is JSON-only and authenticates with a cookie, so validation
/// has to be requested explicitly for every unsafe method. The client obtains the request token
/// from <c>GET /api/auth/csrf</c> and returns it in the
/// <see cref="AuthenticationSetup.AntiforgeryHeaderName"/> header.
/// <para>
/// Sign-in is included on purpose: an unauthenticated forged POST can otherwise log a victim
/// into an attacker-controlled account.
/// </para>
/// </remarks>
internal sealed class AntiforgeryValidationMiddleware(RequestDelegate next, IAntiforgery antiforgery)
{
    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (RequiresAntiforgeryValidation(context.Request.Method))
        {
            try
            {
                await antiforgery.ValidateRequestAsync(context);
            }
            catch (AntiforgeryValidationException)
            {
                // The message is deliberately generic; the exception detail describes the
                // server's token state and is of no use to a legitimate client.
                await Results.Problem(
                        title: "Invalid antiforgery token.",
                        detail: $"Send the token from GET /api/auth/csrf in the " +
                                $"{AuthenticationSetup.AntiforgeryHeaderName} header.",
                        statusCode: StatusCodes.Status400BadRequest)
                    .ExecuteAsync(context);

                return;
            }
        }

        await next(context);
    }

    private static bool RequiresAntiforgeryValidation(string method) =>
        !HttpMethods.IsGet(method)
        && !HttpMethods.IsHead(method)
        && !HttpMethods.IsOptions(method)
        && !HttpMethods.IsTrace(method);
}

internal static class AntiforgeryValidationMiddlewareExtensions
{
    /// <summary>
    /// Adds antiforgery validation for unsafe requests. Register after
    /// <c>UseAuthorization</c> so that an unauthenticated caller still gets 401 rather than 400.
    /// </summary>
    public static IApplicationBuilder UseAntiforgeryValidation(this IApplicationBuilder app) =>
        app.UseMiddleware<AntiforgeryValidationMiddleware>();
}
