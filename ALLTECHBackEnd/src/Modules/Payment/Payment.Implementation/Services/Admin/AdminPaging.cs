using AllTech.Shared.Http;

namespace AllTech.Payments.Implementation.Services.Admin;

internal static class AdminPaging
{
    public const int MaxPageSize = 100;
    public const int ExportBatchSize = 500;

    public static (int Page, int PageSize) Normalize(int pageNumber, int pageSize)
    {
        var page = Math.Max(1, pageNumber);
        var size = Math.Clamp(pageSize <= 0 ? 25 : pageSize, 1, MaxPageSize);
        return (page, size);
    }

    public static PagedResult<T> Result<T>(int page, int pageSize, int total, IReadOnlyList<T> items)
    {
        var totalPages = total == 0 ? 0 : (int)Math.Ceiling(total / (double)pageSize);
        return new PagedResult<T>(page, pageSize, total, totalPages, items);
    }

    public static bool Desc(string? sortDirection) =>
        !string.Equals(sortDirection, "asc", StringComparison.OrdinalIgnoreCase);

    public static string MaskSecret(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "********";
        if (value.Length <= 4)
            return new string('*', value.Length);
        return new string('*', Math.Max(4, value.Length - 4)) + value[^4..];
    }

    public static string MaskBeneficiary(string? destinationType, string? destinationRef)
    {
        if (string.IsNullOrWhiteSpace(destinationRef))
            return destinationType ?? "unknown";
        var masked = destinationRef.Length <= 4
            ? new string('*', destinationRef.Length)
            : $"{destinationRef[..Math.Min(2, destinationRef.Length)]}****{destinationRef[^2..]}";
        return string.IsNullOrWhiteSpace(destinationType) ? masked : $"{destinationType}:{masked}";
    }
}
