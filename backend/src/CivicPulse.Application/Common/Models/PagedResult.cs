namespace CivicPulse.Application.Common.Models;

/// <summary>Standard envelope for paginated list responses.</summary>
public sealed record PagedResult<T>
{
    public IReadOnlyList<T> Items { get; init; } = [];
    public int Page { get; init; }
    public int PageSize { get; init; }
    public int TotalCount { get; init; }
    public int TotalPages => PageSize == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
    public bool HasPreviousPage => Page > 1;
    public bool HasNextPage => Page < TotalPages;

    public static PagedResult<T> Create(IReadOnlyList<T> items, int page, int pageSize, int totalCount) => new()
    {
        Items = items,
        Page = page,
        PageSize = pageSize,
        TotalCount = totalCount
    };

    public PagedResult<TOut> Map<TOut>(Func<T, TOut> selector) =>
        PagedResult<TOut>.Create(Items.Select(selector).ToList(), Page, PageSize, TotalCount);
}
