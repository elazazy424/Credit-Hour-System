using Microsoft.EntityFrameworkCore;

namespace CHS.BLL.Common
{
    /// <summary>Page number (from 1) and page size (1-100) from the query string.</summary>
    public sealed record PageRequest(int Page = 1, int PageSize = 20)
    {
        public const int MaxPageSize = 100;

        public int SafePage => Page < 1 ? 1 : Page;
        public int SafePageSize => PageSize < 1 ? 20 : Math.Min(PageSize, MaxPageSize);
        public int Skip => (SafePage - 1) * SafePageSize;
    }

    public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
    {
        public int TotalPages => PageSize == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
        public bool HasNextPage => Page < TotalPages;
    }

    public static class PagingExtensions
    {
        public static async Task<PagedResult<T>> ToPagedAsync<T>(this IQueryable<T> query, PageRequest page, CancellationToken ct = default)
        {
            var total = await query.CountAsync(ct);
            var items = await query.Skip(page.Skip).Take(page.SafePageSize).ToListAsync(ct);
            return new PagedResult<T>(items, page.SafePage, page.SafePageSize, total);
        }
    }
}
