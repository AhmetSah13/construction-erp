namespace ConstructionERP.Application.Common;

/// <summary>
/// One page of a list endpoint, together with the total the filter matched.
/// </summary>
public sealed record PagedResult<TItem>(
    IReadOnlyList<TItem> Items,
    int Page,
    int PageSize,
    int TotalCount)
{
    public int TotalPages => PageSize <= 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
}

/// <summary>
/// The page number and size a list request asked for, clamped to what the API is willing to
/// serve. Every list endpoint binds through this so that the bounds are stated once.
/// </summary>
public readonly record struct Pagination
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 200;

    private Pagination(int page, int pageSize)
    {
        Page = page;
        PageSize = pageSize;
    }

    public int Page { get; }

    public int PageSize { get; }

    public int Skip => (Page - 1) * PageSize;

    /// <summary>
    /// Clamps a requested page and size. Out-of-range values are corrected rather than
    /// rejected: a client asking for page 0 wants the first page, and no caller benefits from
    /// a validation error about it.
    /// </summary>
    public static Pagination From(int? page, int? pageSize) =>
        new(
            Math.Max(page ?? 1, 1),
            Math.Clamp(pageSize ?? DefaultPageSize, 1, MaxPageSize));
}
