namespace AllTech.Merchants.Implementation.Developer.DTOs;

public sealed record DeveloperDashboardDto(
    DeveloperMetricsDto Metrics,
    DeveloperChecklistDto Checklist,
    IReadOnlyList<DeveloperApiCallDto> RecentCalls,
    IReadOnlyList<DeveloperTrafficPointDto>? TrafficHistory = null,
    IReadOnlyList<DeveloperEndpointShareDto>? EndpointBreakdown = null);

public sealed record DeveloperMetricsDto(
    long RequestsToday,
    string RequestsDelta,
    decimal ErrorRate,
    string ErrorRateDelta,
    long AvgLatencyMs,
    string LatencyDelta,
    long TotalRequests,
    long SuccessRequests,
    long FailedRequests);

public sealed record DeveloperChecklistDto(
    bool KeysConfigured,
    string? PublicKey,
    bool WebhooksConfigured,
    int WebhookCount,
    bool TestPaymentCompleted,
    int CompletedCount,
    int TotalCount,
    int ProgressPercent);

public sealed record DeveloperApiCallDto(
    string Id,
    DateTime Timestamp,
    string Method,
    string Endpoint,
    int StatusCode,
    string StatusText,
    long LatencyMs,
    string Environment,
    string? IpAddress,
    string? Payload,
    string? Response);

public sealed record DeveloperTrafficPointDto(
    string Label,
    long Requests,
    long AvgLatencyMs,
    long Errors);

public sealed record DeveloperEndpointShareDto(
    string Endpoint,
    string Method,
    long Calls,
    decimal Percentage);

public sealed record SimulateDeveloperCallRequest(
    string? Endpoint,
    string? Method,
    decimal? Amount,
    string? Currency,
    string? Provider);
