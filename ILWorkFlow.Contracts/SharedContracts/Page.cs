using ILWorkFlow.Contracts.Common;

namespace ILWorkFlow.Contracts.SharedContracts;

/// <summary>One page of a list, the same shape for every paged API: items, the page asked for, and the total across all
/// pages (so a client can work out the page count).</summary>
public sealed record Page<T>(IReadOnlyList<T> Items, int PageNo, int PageSize, long TotalCount);

/// <summary>page_no (from 1) and page_size (1 to <see cref="MaxSize"/>), the paging fields every paged request carries.</summary>
public static class Paging
{
    public const int DefaultSize = 50, MaxSize = 100;

    /// <summary>400 when page_no or page_size is out of range.</summary>
    public static void Check(int pageNo, int pageSize)
    {
        if (pageNo < 1) throw Errors.Validation("page_no must be 1 or more.", "page_no");
        if (pageSize is < 1 or > MaxSize) throw Errors.Validation($"page_size must be between 1 and {MaxSize}.", "page_size");
    }

    /// <summary>The rows to skip before the page.</summary>
    public static int Skip(int pageNo, int pageSize) => (pageNo - 1) * pageSize;

    /// <summary>One page of a list already in memory.</summary>
    public static Page<T> Of<T>(IReadOnlyList<T> all, int pageNo, int pageSize)
    {
        Check(pageNo, pageSize);
        return new(all.Skip(Skip(pageNo, pageSize)).Take(pageSize).ToList(), pageNo, pageSize, all.Count);
    }
}
