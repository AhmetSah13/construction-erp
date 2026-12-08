using System.Text.Json;
using ConstructionERP.Application.Finance;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ConstructionERP.Infrastructure.Caching;

/// <summary>
/// Cache-aside store for the project revenue summary, the one cached read model.
/// </summary>
/// <remarks>
/// <b>Source of truth.</b> PostgreSQL. A value is only ever a copy of a query result; it is
/// never written to by business operations, and an expired, evicted or unavailable entry just
/// means the query runs.
/// <para>
/// <b>Key isolation.</b> The key is <c>erp:project-revenue-summary:v1:{projectId}</c>. The
/// summary is identical for every caller who may read it: every business permission is
/// satisfied by the same role today (see PermissionPolicies) and the endpoint authorizes the
/// request before this class is reached, so no per-user or per-role dimension exists to isolate.
/// If narrower roles ever see different data, the key must gain that dimension. The <c>v1</c>
/// segment is bumped whenever the cached shape changes.
/// </para>
/// <para>
/// <b>Failure policy.</b> Every Redis interaction is wrapped: an outage is logged at Warning and
/// the request is served from PostgreSQL. A cache fault never fails a read and never fails or
/// rolls back a write (invalidation runs after the database transaction has committed).
/// </para>
/// <para>
/// <b>Known limit.</b> A read that started before a commit can repopulate the key just after the
/// invalidation and serve a stale value until the TTL expires. The short TTL bounds that window.
/// </para>
/// </remarks>
public sealed partial class ProjectRevenueSummaryCache(
    IDistributedCache cache,
    IOptions<CachingOptions> options,
    ILogger<ProjectRevenueSummaryCache> logger)
{
    private const string KeyPrefix = "erp:project-revenue-summary:v1:";

    private readonly TimeSpan _ttl = TimeSpan.FromSeconds(options.Value.ProjectRevenueSummaryTtlSeconds);

    private bool Enabled => _ttl > TimeSpan.Zero;

    public static string KeyFor(Guid projectId) => KeyPrefix + projectId.ToString("N");

    public async Task<ProjectRevenueSummaryResponse?> GetOrCreateAsync(
        Guid projectId,
        Func<CancellationToken, Task<ProjectRevenueSummaryResponse?>> load,
        CancellationToken cancellationToken)
    {
        if (!Enabled) return await load(cancellationToken);

        var key = KeyFor(projectId);
        var cached = await TryReadAsync(key, cancellationToken);
        if (cached is not null) return cached;

        var fresh = await load(cancellationToken);

        // A missing project is not cached: the project may be created next.
        if (fresh is not null) await TryWriteAsync(key, fresh, cancellationToken);

        return fresh;
    }

    public async Task InvalidateAsync(IEnumerable<Guid> projectIds)
    {
        foreach (var projectId in projectIds)
        {
            try
            {
                await cache.RemoveAsync(KeyFor(projectId));
            }
            catch (Exception exception)
            {
                LogInvalidationFailed(exception, projectId);
            }
        }
    }

    private async Task<ProjectRevenueSummaryResponse?> TryReadAsync(string key, CancellationToken cancellationToken)
    {
        try
        {
            var bytes = await cache.GetAsync(key, cancellationToken);
            return bytes is null ? null : JsonSerializer.Deserialize<ProjectRevenueSummaryResponse>(bytes);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogReadFailed(exception);
            return null;
        }
    }

    private async Task TryWriteAsync(
        string key, ProjectRevenueSummaryResponse value, CancellationToken cancellationToken)
    {
        try
        {
            await cache.SetAsync(
                key,
                JsonSerializer.SerializeToUtf8Bytes(value),
                new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = _ttl },
                cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogWriteFailed(exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "Could not invalidate cached revenue summary for project {ProjectId}; it expires after its TTL.")]
    private partial void LogInvalidationFailed(Exception exception, Guid projectId);

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "Revenue summary cache read failed; falling back to the database.")]
    private partial void LogReadFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "Revenue summary cache write failed; the result is still returned.")]
    private partial void LogWriteFailed(Exception exception);
}
