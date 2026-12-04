using System;

namespace AllTech.Payments.Implementation.DTOs;

public record MerchantProfileDto
{
    public Guid Id { get; init; }
    public string? LegalEntityType { get; init; }
    public string LegalName { get; init; } = string.Empty;
    public string? TradeName { get; init; }
    public string BusinessName => !string.IsNullOrWhiteSpace(TradeName) ? TradeName : LegalName;
    public string? Tin { get; init; }
    public string? RegistrationNumber { get; init; }
    public string? BusinessSector { get; init; }
    public string? SupportEmail { get; init; }
    public string? SupportPhone { get; init; }
    public string? PhysicalAddress { get; init; }
    public string? Website { get; init; }
    public string? Status { get; init; }
}

