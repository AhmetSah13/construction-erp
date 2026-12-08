namespace ConstructionERP.Api.BackgroundJobs;

/// <summary>Bound from the <c>BackgroundJobs</c> configuration section.</summary>
public sealed class BackgroundJobOptions
{
    public const string SectionName = "BackgroundJobs";

    /// <summary>
    /// Runs the Hangfire server, registers the recurring job and maps the dashboard. Off by
    /// default so the API (and its tests) need nothing beyond PostgreSQL.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>Cron expression (UTC) of the overdue receivables summary. Default: daily 06:00.</summary>
    public string OverdueReceivablesCron { get; set; } = "0 6 * * *";

    /// <summary>Hangfire worker threads. One is enough for a single small daily job.</summary>
    public int WorkerCount { get; set; } = 1;
}
