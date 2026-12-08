namespace ConstructionERP.Infrastructure.Caching;

/// <summary>Bound from the <c>Caching</c> configuration section.</summary>
public sealed class CachingOptions
{
    public const string SectionName = "Caching";

    /// <summary>
    /// Redis connection string. Empty means "no Redis": an in-process distributed cache is used
    /// instead, so the API and its tests run without any extra infrastructure.
    /// </summary>
    public string? RedisConnectionString { get; set; }

    /// <summary>Lifetime of a cached project revenue summary. Zero or less disables caching.</summary>
    public int ProjectRevenueSummaryTtlSeconds { get; set; } = 60;
}
