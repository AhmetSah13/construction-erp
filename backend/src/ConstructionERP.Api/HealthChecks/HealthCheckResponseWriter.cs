using System.Text.Json;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ConstructionERP.Api.HealthChecks;

/// <summary>
/// Writes health-check results as JSON.
/// </summary>
/// <remarks>
/// The payload deliberately contains only check names, statuses and durations. Exception
/// messages, stack traces, connection strings and host names are never written, in any
/// environment, because the health endpoints are anonymous.
/// </remarks>
public static class HealthCheckResponseWriter
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = false,
    };

    public static Task WriteAsync(HttpContext context, HealthReport report)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(report);

        context.Response.ContentType = "application/json; charset=utf-8";

        var payload = new
        {
            status = report.Status.ToString(),
            totalDurationMs = Math.Round(report.TotalDuration.TotalMilliseconds, 1),
            checks = report.Entries.Select(entry => new
            {
                name = entry.Key,
                status = entry.Value.Status.ToString(),
                durationMs = Math.Round(entry.Value.Duration.TotalMilliseconds, 1),
            }),
        };

        return context.Response.WriteAsync(JsonSerializer.Serialize(payload, SerializerOptions));
    }
}
