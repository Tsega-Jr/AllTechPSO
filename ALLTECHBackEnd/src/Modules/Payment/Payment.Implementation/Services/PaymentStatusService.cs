using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Payments.Implementation.Providers.ProviderAdapters;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Shared.Exceptions;

namespace AllTech.Payments.Implementation.Services;

/// <summary>
/// Implements API 6 — Verify Payment Status.
///
/// Provider Safety Contract:
///   Only TELEBIRR performs a live external query.
///   CBE Birr, M-Pesa, Awash, and Cybersource all return a
///   hardcoded IsPaid=true stub — querying them would fabricate
///   successful payments. Those providers return an explicit
///   "unsupported" response instead. IsPaid is NEVER inferred
///   from a stubbed adapter.
///
/// Ownership: merchantId is verified against intent.MerchantId
///   before any provider query is made.
/// </summary>
public class PaymentStatusService : IPaymentStatusService
{
    // Only these provider codes support a real live status query.
    private static readonly HashSet<string> LiveQueryProviders = ProviderCallbackPolicy.LiveQueryProviders;

    private readonly PaymentDbContext _dbContext;
    private readonly IEnumerable<IProviderAdapter> _adapters;
    private readonly IPaymentIntentService _intentService;
    private readonly ILogger<PaymentStatusService> _logger;

    public PaymentStatusService(
        PaymentDbContext dbContext,
        IEnumerable<IProviderAdapter> adapters,
        IPaymentIntentService intentService,
        ILogger<PaymentStatusService> logger)
    {
        _dbContext = dbContext;
        _adapters = adapters;
        _intentService = intentService;
        _logger = logger;
    }

    public async Task<PaymentStatusInquiryDto> InquireStatusAsync(
        string refOrId,
        Guid merchantId,
        CancellationToken cancellationToken = default)
    {
        // ── 1. Resolve the PaymentIntent ────────────────────────────────
        var intent = Guid.TryParse(refOrId.Trim(), out var intentGuid)
            ? await _dbContext.PaymentIntents
                .AsNoTracking()
                .Include(i => i.Attempts)
                .FirstOrDefaultAsync(i => i.Id == intentGuid, cancellationToken)
            : await _dbContext.PaymentIntents
                .AsNoTracking()
                .Include(i => i.Attempts)
                .FirstOrDefaultAsync(i => i.MerchantOrderId == refOrId, cancellationToken);

        if (intent is null)
            throw new DomainException(StatusCodes.Status404NotFound,
                "payment.not_found",
                $"No payment found for reference '{refOrId}'.");

        // ── 2. Merchant ownership check ─────────────────────────────────
        if (intent.MerchantId != merchantId)
            throw new DomainException(StatusCodes.Status403Forbidden,
                "payment.access_denied",
                "You do not have access to this payment.");

        // ── 3. If already in a terminal state, return without querying ──
        var terminalStatuses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "succeeded", "failed", "canceled", "expired", "refunded", "disputed" };

        if (terminalStatuses.Contains(intent.Status))
        {
            var isPaid = intent.Status.Equals("succeeded", StringComparison.OrdinalIgnoreCase);
            return new PaymentStatusInquiryDto(
                refOrId,
                intent.Status.ToUpperInvariant(),
                isPaid,
                null,
                isPaid
                    ? "Payment has been confirmed and captured."
                    : $"Payment is in terminal state: {intent.Status}.",
                DateTime.UtcNow);
        }

        // ── 4. Find latest successful/pending attempt with a provider reference ──
        var attempt = intent.Attempts
            .Where(a => !string.IsNullOrWhiteSpace(a.ProviderReference)
                     && !string.IsNullOrWhiteSpace(a.ProviderCode))
            .OrderByDescending(a => a.StartedAt)
            .FirstOrDefault();

        if (attempt is null)
        {
            // No attempt yet — return current intent status
            return new PaymentStatusInquiryDto(
                refOrId,
                intent.Status.ToUpperInvariant(),
                false,
                null,
                "Payment has not been attempted with any provider yet.",
                DateTime.UtcNow);
        }

        // ── 5. Provider safety gate ─────────────────────────────────────
        var providerCode = (attempt.ProviderCode ?? string.Empty).Trim().ToUpperInvariant();

        if (!LiveQueryProviders.Contains(providerCode))
        {
            // Stubbed adapters must NEVER be queried — return safe unsupported response.
            _logger.LogInformation(
                "Live status query skipped for provider {Provider} on intent {IntentId} — stub adapter",
                providerCode, intent.Id);

            return new PaymentStatusInquiryDto(
                refOrId,
                intent.Status.ToUpperInvariant(),
                false,
                attempt.ProviderReference,
                $"Live payment status query is not available for provider '{providerCode}'. " +
                "Check your payment notifications or webhook callbacks for status updates.",
                DateTime.UtcNow);
        }

        // ── 6. Query live provider (Telebirr only) ──────────────────────
        var adapter = _adapters.FirstOrDefault(a =>
            a.ProviderCode.Equals(providerCode, StringComparison.OrdinalIgnoreCase));

        if (adapter is null)
        {
            return new PaymentStatusInquiryDto(
                refOrId,
                intent.Status.ToUpperInvariant(),
                false,
                attempt.ProviderReference,
                $"Provider adapter '{providerCode}' could not be resolved.",
                DateTime.UtcNow);
        }

        try
        {
            var providerStatus = await adapter.QueryPaymentAsync(
                attempt.ProviderReference!,
                cancellationToken);

            // ── 7. If provider confirms paid and intent not yet succeeded, confirm ──
            // A "paid" answer for a different amount is not this payment being paid.
            var amountMatches = ProviderCallbackPolicy.AmountMatches(attempt.AmountMinorUnits, providerStatus.PaidAmountMinorUnits);
            if (providerStatus.IsPaid && !amountMatches)
            {
                _logger.LogError(
                    "Provider {Provider} reports intent {IntentId} paid with {Paid} minor units, but {Expected} were due; not confirming",
                    providerCode, intent.Id, providerStatus.PaidAmountMinorUnits, attempt.AmountMinorUnits);
            }

            if (providerStatus.IsPaid && amountMatches
                && !intent.Status.Equals("succeeded", StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogInformation(
                    "Provider {Provider} confirmed payment for intent {IntentId}. Updating status to succeeded.",
                    providerCode, intent.Id);

                try
                {
                    await _intentService.ConfirmPaymentStatusAsync(intent.Id, "succeeded", cancellationToken);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex,
                        "Failed to confirm succeeded status for intent {IntentId} after provider query",
                        intent.Id);
                }
            }

            var confirmedPaid = providerStatus.IsPaid && amountMatches;
            var finalStatus = confirmedPaid ? "SUCCEEDED" : intent.Status.ToUpperInvariant();
            return new PaymentStatusInquiryDto(
                refOrId,
                finalStatus,
                confirmedPaid,
                providerStatus.ProviderReference,
                confirmedPaid
                    ? "Payment confirmed by provider."
                    : providerStatus.IsPaid
                        ? "Provider reports a payment for a different amount; it needs manual review."
                        : $"Provider reports status: {providerStatus.RawStatus}.",
                DateTime.UtcNow);
        }
        catch (Exception ex) when (ex is not DomainException)
        {
            _logger.LogWarning(ex,
                "Provider query failed for {Provider} on attempt {AttemptId}",
                providerCode, attempt.Id);

            return new PaymentStatusInquiryDto(
                refOrId,
                intent.Status.ToUpperInvariant(),
                false,
                attempt.ProviderReference,
                "Provider status query failed. Please try again or check your payment notifications.",
                DateTime.UtcNow);
        }
    }
}
