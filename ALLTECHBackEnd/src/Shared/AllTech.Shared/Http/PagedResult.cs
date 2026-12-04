namespace AllTech.Shared.Http;

public record PagedResult<T>(int Page, int PageSize, int TotalCount, int TotalPages, IReadOnlyList<T> Items);
