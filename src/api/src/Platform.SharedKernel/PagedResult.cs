namespace Platform.SharedKernel;

/// <summary>Paged list response: <c>{ items, page, pageSize, total }</c> (API contract section 11).</summary>
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int Total);
