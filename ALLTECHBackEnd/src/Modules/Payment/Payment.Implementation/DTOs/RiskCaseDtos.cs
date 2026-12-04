using System;
using System.Collections.Generic;
using AllTech.Shared.Http;

namespace AllTech.Payments.Implementation.DTOs;

// ── Risk Case DTOs ───────────────────────────────────────────────────────

public record RiskCaseDto(
    Guid Id,
    Guid MerchantId,
    Guid? PaymentIntentId,
    string CaseType,
    string Status,
    string? Description,
    DateTime? DeadlineUtc,
    string? ResolutionNote,
    DateTime? ResolvedAtUtc,
    IReadOnlyList<RiskEvidenceDto> Evidences,
    DateTime CreatedAtUtc);

public record RiskEvidenceDto(
    Guid Id,
    Guid RiskCaseId,
    string FileName,
    string MimeType,
    long FileSizeBytes,
    DateTime SubmittedAtUtc);

// ── Payment Status DTOs ──────────────────────────────────────────────────

public record PaymentStatusInquiryDto(
    string Reference,
    string Status,
    bool IsPaid,
    string? ProviderReference,
    string Message,
    DateTime CheckedAtUtc);
