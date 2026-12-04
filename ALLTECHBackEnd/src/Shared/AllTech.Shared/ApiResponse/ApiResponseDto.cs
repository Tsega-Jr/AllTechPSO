namespace AllTech.Shared.ApiResponse;

/// <summary>
/// Consistent API response envelope. All controller actions wrap results in this shape.
/// </summary>
public sealed record ApiResponse<T>(bool Success, T? Data, ApiError? Error = null)
{
    public static ApiResponse<T> Ok(T data) => new(true, data);
    public static ApiResponse<T> Fail(string code, string message) => new(false, default, new ApiError(code, message));
}

public sealed record ApiError(string Code, string Message);

public sealed record MessageResponse(string Message);

public sealed record PingResponse(string Service, string Version, string Status, string Database, DateTime TimestampUtc);