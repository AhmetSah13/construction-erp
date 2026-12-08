using Serilog;
using Serilog.Events;
using Serilog.Formatting.Compact;

namespace ConstructionERP.Api.Observability;

/// <summary>
/// Structured (JSON) logging with Serilog. Console only: log shipping is the platform's job
/// (Docker/journald), so no Seq or Elasticsearch sink is wired in.
/// </summary>
/// <remarks>
/// What is deliberately NOT logged: request or response bodies, headers, cookies, query strings
/// and SQL parameter values. The request log line carries method, path (no query), status code
/// and duration only. Minimum levels come from the <c>Serilog</c> configuration section so they
/// can be changed per environment without a rebuild.
/// </remarks>
public static class LoggingSetup
{
    private static readonly string[] QuietPathPrefixes = ["/health"];

    public static void AddStructuredLogging(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        // The default console provider would duplicate every event next to the Serilog sink.
        builder.Logging.ClearProviders();

        builder.Host.UseSerilog(
            (context, services, configuration) => configuration
                .ReadFrom.Configuration(context.Configuration)
                .ReadFrom.Services(services)
                .Enrich.FromLogContext()
                .Enrich.WithProperty("Application", "ConstructionERP.Api")
                .Enrich.WithProperty("Environment", context.HostingEnvironment.EnvironmentName)
                // Rendered compact JSON: one JSON object per line, includes the trace and span
                // ids of the current Activity (@tr / @sp), which correlates logs with traces.
                .WriteTo.Console(new RenderedCompactJsonFormatter()),
            // Forward to providers other than Console too (kept for the in-memory capture
            // provider the integration tests register).
            writeToProviders: true);
    }

    public static void UseStructuredRequestLogging(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.UseMiddleware<CorrelationIdMiddleware>();
        app.UseSerilogRequestLogging(options =>
        {
            options.GetLevel = static (httpContext, _, exception) =>
            {
                if (exception is not null || httpContext.Response.StatusCode >= 500)
                {
                    return LogEventLevel.Error;
                }

                return IsQuietPath(httpContext.Request.Path)
                    ? LogEventLevel.Verbose
                    : LogEventLevel.Information;
            };
        });
    }

    private static bool IsQuietPath(PathString path) =>
        QuietPathPrefixes.Any(prefix => path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase));
}
