using System;
using System.Collections.Generic;

namespace AllTech.Payments.Implementation.DTOs;

public record CreatePaymentLinkRequestDto(
    string Mode,
    long Amount,
    string Currency = "ETB",
    string? Title = null,
    string? Description = null,
    string? ItemType = null,
    string? ItemTypeOther = null,
    IReadOnlyList<PaymentLinkLineItemRequestDto>? LineItems = null,
    DateTime? ExpiresAtUtc = null,
    int? MaxUses = null,
    IReadOnlyList<PaymentLinkInviteRequestDto>? Invites = null);

public record PaymentLinkLineItemRequestDto(
    string Label,
    long AmountMinorUnits,
    int Quantity = 1);

public record PaymentLinkInviteRequestDto(
    string? Name = null,
    string? Email = null,
    string? Phone = null);

public record PaymentLinkStatusRequestDto(
    string Status = "active");

public record PaymentLinkLineItemDto(
    string Label,
    long AmountMinorUnits,
    int Quantity);

public record PaymentLinkInviteDto(
    Guid Id,
    string? Name,
    string? Email,
    string? Phone,
    string Status,
    string? Error,
    DateTime? SentAtUtc);

public record PaymentLinkDto(
    Guid Id,
    Guid MerchantId,
    string Slug,
    string Url,
    string Title,
    string? Description,
    string Mode,
    long Amount,
    string Currency,
    string? ItemType,
    string? ItemTypeOther,
    IReadOnlyList<PaymentLinkLineItemDto> LineItems,
    string Status,
    DateTime? ExpiresAtUtc,
    int? MaxUses,
    int UsesCount,
    DateTime? LastUsedAtUtc,
    IReadOnlyList<PaymentLinkInviteDto> Invites,
    DateTime CreatedAtUtc);

public record PaymentLinkCheckoutDto(
    Guid IntentId,
    string CheckoutUrl,
    string Title,
    long Amount,
    string Currency);
