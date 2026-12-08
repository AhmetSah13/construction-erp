using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace ConstructionERP.Api.Observability;

/// <summary>Bound from the <c>Telemetry</c> configuration section.</summary>
public sealed class TelemetryOptions
{
    public const string SectionName = "Telemetry";

    public const string ExporterNone = "none";
    public const string ExporterConsole = "console";
    public const string ExporterOtlp = "otlp";

    /// <summary><c>none</c> (default), <c>console</c> or <c>otlp</c>.</summary>
    public string Exporter { get; set; } = ExporterNone;

    /// <summary>OTLP endpoint, for example <c>http://localhost:4317</c>. Used when Exporter is <c>otlp</c>.</summary>
    public string? OtlpEndpoint { get; set; }

    public string ServiceName { get; set; } = "construction-erp-api";
}

/// <summary>
/// OpenTelemetry traces and metrics: incoming requests, outgoing HTTP calls and PostgreSQL
/// commands, plus request-duration metrics.
/// </summary>
/// <remarks>
/// Instrumentation is always registered, so every request has a trace id that Serilog writes
/// next to each log line (<c>@tr</c>/<c>@sp</c>), which is what correlates logs with traces.
/// Without an exporter nothing leaves the process.
/// <para>
/// Nothing sensitive is added: ASP.NET Core spans carry method, route and status (not the query
/// string, headers or bodies unless enabled, which they are not) and the Npgsql spans carry the
/// SQL text with parameter placeholders only; parameter values are never recorded.
/// </para>
/// </remarks>
public static class TelemetrySetup
{
    public static void AddTelemetry(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var options = builder.Configuration.GetSection(TelemetryOptions.SectionName)
            .Get<TelemetryOptions>() ?? new TelemetryOptions();
        var exporter = options.Exporter.Trim().ToLowerInvariant();

        var telemetry = builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(options.ServiceName))
            .WithTracing(tracing =>
            {
                tracing
                    .AddAspNetCoreInstrumentation(aspNet =>
                        // Health probes would drown the real traffic.
                        aspNet.Filter = context => !context.Request.Path.StartsWithSegments("/health"))
                    .AddHttpClientInstrumentation()
                    // Npgsql publishes its own ActivitySource; no extra package is needed.
                    .AddSource("Npgsql");

                if (exporter == TelemetryOptions.ExporterConsole) tracing.AddConsoleExporter();
                if (exporter == TelemetryOptions.ExporterOtlp) tracing.AddOtlpExporter(ConfigureOtlp(options));
            })
            .WithMetrics(metrics =>
            {
                // http.server.request.duration (histogram) comes from the ASP.NET Core meter.
                metrics.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation();

                if (exporter == TelemetryOptions.ExporterConsole) metrics.AddConsoleExporter();
                if (exporter == TelemetryOptions.ExporterOtlp) metrics.AddOtlpExporter(ConfigureOtlp(options));
            });

        _ = telemetry;
    }

    private static Action<OpenTelemetry.Exporter.OtlpExporterOptions> ConfigureOtlp(TelemetryOptions options) =>
        otlp =>
        {
            if (!string.IsNullOrWhiteSpace(options.OtlpEndpoint)) otlp.Endpoint = new Uri(options.OtlpEndpoint);
        };
}
