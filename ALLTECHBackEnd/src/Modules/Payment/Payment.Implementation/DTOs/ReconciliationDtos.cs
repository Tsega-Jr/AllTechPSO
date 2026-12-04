using System;

namespace AllTech.Payments.Implementation.DTOs;

public record ReconciliationSummaryDto
{
    public string ProviderCode { get; init; } = string.Empty;
    public DateTime FromUtc { get; init; }
    public DateTime ToUtc { get; init; }
    public int TotalMatched { get; init; }
    public int TotalMismatched { get; init; }
    public int TotalMissing { get; init; }
    public int TotalExtra { get; init; }
}
