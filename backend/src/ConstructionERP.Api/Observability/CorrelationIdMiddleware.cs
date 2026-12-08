using System.Diagnostics;
using System.Text.RegularExpressions;
using Serilog.Context;

namespace ConstructionERP.Api.Observability;

/// <summary>
/// Gives every request a correlation identifier, returns it in the response and attaches it to
/// every log event written while the request is processed.
/// </summary>
/// <remarks>
/// A caller-supplied <c>X-Correlation-Id</c> is accepted only if it is short and made of safe
/// characters; anything else is replaced. This keeps a hostile header from forging or injecting
/// content into the log stream. When no valid header is sent, the W3C trace id of the current
/// activity is reused, so the same value links the log lines to the OpenTelemetry trace.
/// </remarks>
internal sealed partial class CorrelationIdMiddleware(RequestDelegate next)
{
    public const string HeaderName = "X-Correlation-Id";
    public const string LogPropertyName = "CorrelationId";

    private const int MaxLength = 64;

    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = ResolveCorrelationId(context);

        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = correlationId;
            return Task.CompletedTask;
        });

        using (LogContext.PushProperty(LogPropertyName, correlationId))
        {
            await next(context);
        }
    }

    private static string ResolveCorrelationId(HttpContext context)
    {
        var supplied = context.Request.Headers[HeaderName].ToString();
        if (supplied.Length is > 0 and <= MaxLength && SafeValue().IsMatch(supplied))
        {
            return supplied;
        }

        return Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N");
    }

    [GeneratedRegex("^[A-Za-z0-9_-]+$")]
    private static partial Regex SafeValue();
}
