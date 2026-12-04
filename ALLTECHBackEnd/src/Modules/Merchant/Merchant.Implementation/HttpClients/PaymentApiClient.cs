using System.IO;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using AllTech.Shared.Exceptions;
using AllTech.Shared.Http;

namespace AllTech.Merchants.Implementation.HttpClients;

public interface IPaymentApiClient
{
    Task<PaymentLedgerBalanceDto> GetMerchantBalanceAsync(
        Guid merchantId,
        string currency = "ETB",
        CancellationToken ct = default);

    Task<IReadOnlyList<PaymentLedgerEntryDto>> GetMerchantEntriesAsync(
        Guid merchantId,
        int limit = 50,
        CancellationToken ct = default);

    Task<IReadOnlyList<PaymentRefundDto>> GetRefundsForMerchantAsync(
        Guid merchantId,
        int limit = 50,
        CancellationToken ct = default);

    Task<PagedResult<PaymentIntentSummaryDto>> GetMerchantIntentsAsync(
        Guid merchantId,
        string? status = null,
        DateTime? from = null,
        DateTime? to = null,
        string? search = null,
        int page = 1,
        int pageSize = 20,
        string? provider = null,
        string? paymentMethod = null,
        string? sortBy = null,
        string? sortDir = null,
        CancellationToken ct = default);

    Task<PagedResult<MerchantCustomerListItemDto>> GetMerchantCustomersAsync(
        Guid merchantId,
        string? search = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 20,
        CancellationToken ct = default);

    Task<PaymentRefundDto> CreateRefundAsync(
        Guid paymentIntentId,
        long amount,
        string? reason = null,
        CancellationToken ct = default);

    Task<IReadOnlyList<PaymentRefundDto>> GetRefundsForIntentAsync(
        Guid paymentIntentId,
        CancellationToken ct = default);

    Task<IReadOnlyList<PaymentPayoutDto>> GetMerchantPayoutsAsync(
        Guid merchantId,
        int limit = 50,
        CancellationToken ct = default);

    Task<PaymentPayoutDto> RequestPayoutAsync(
        Guid merchantId,
        long amount,
        string currency,
        string destinationType,
        string destinationRef,
        string? description = null,
        CancellationToken ct = default,
        string? idempotencyKey = null);

    Task<PaymentFinancialSummaryDto?> GetMerchantFinancialSummaryAsync(
        Guid merchantId,
        DateTime? fromUtc = null,
        DateTime? toUtc = null,
        CancellationToken ct = default);

    Task<PaymentSettlementCalculationDto> CalculateSettlementAsync(
        Guid merchantId,
        DateTime? cutoffTimeUtc = null,
        string currency = "ETB",
        CancellationToken ct = default);

    Task<bool> ResendReceiptAsync(
        Guid intentId,
        string? overridePhone = null,
        string? overrideEmail = null,
        CancellationToken ct = default);

    Task<IReadOnlyList<PaymentLinkDto>> GetPaymentLinksAsync(
        Guid merchantId,
        CancellationToken ct = default);

    Task<PaymentLinkDto?> GetPaymentLinkAsync(
        Guid merchantId,
        Guid paymentLinkId,
        CancellationToken ct = default);

    Task<PaymentLinkDto> CreatePaymentLinkAsync(
        Guid merchantId,
        CreatePaymentLinkRequestDto request,
        CancellationToken ct = default);

    Task<PaymentLinkDto> UpdatePaymentLinkStatusAsync(
        Guid merchantId,
        Guid paymentLinkId,
        string status,
        CancellationToken ct = default);

    Task<PaymentIntentLookupDto?> GetPaymentIntentAsync(
        Guid intentId,
        CancellationToken ct = default);

    Task<PaymentLinkCheckoutDto> OpenPaymentLinkCheckoutAsync(
        string slug,
        CancellationToken ct = default);

    Task<PaymentStatusInquiryDto?> InquirePaymentStatusAsync(
        Guid merchantId,
        string paymentRefOrId,
        CancellationToken ct = default);

    Task<PagedResult<PaymentSettlementBatchDto>> GetSettlementBatchesAsync(
        Guid merchantId,
        int page = 1,
        int pageSize = 20,
        CancellationToken ct = default);

    Task<PagedResult<PaymentRiskCaseDto>> GetMerchantRiskCasesAsync(
        Guid merchantId,
        int page = 1,
        int pageSize = 20,
        CancellationToken ct = default);

    Task<PaymentRiskEvidenceDto> SubmitRiskCaseEvidenceAsync(
        Guid caseId,
        Guid merchantId,
        Stream fileStream,
        string fileName,
        string contentType,
        CancellationToken ct = default);

}


public record PaymentIntentLookupDto(
    Guid Id,
    Guid MerchantId,
    string? OrderReference,
    long Amount,
    long AmountMinorUnits,
    string Currency,
    string Status,
    DateTime CreatedAtUtc,
    string? MerchantOrderId = null,
    string? Title = null,
    string? Description = null,
    string? ReturnUrl = null,
    string? CheckoutUrl = null,
    string? CustomerName = null,
    string? CustomerPhone = null,
    string? CustomerEmail = null,
    string? MerchantName = null,
    MerchantBrandingDto? Branding = null,
    DateTime? ExpiresAtUtc = null,
    DateTime? ExpiresAt = null,
    bool IsSandbox = false);

/// <summary>Mirrors MerchantBrandingDto on the Payment service.</summary>
public record MerchantBrandingDto(
    string BusinessName,
    string? LogoUrl = null,
    string? PrimaryColor = null,
    string? AccentColor = null,
    string? SupportEmail = null,
    string? SupportPhone = null,
    bool IsVerified = true);

/// <summary>Mirrors PaymentLinkCheckoutDto on the Payment service.</summary>
public record PaymentLinkCheckoutDto(
    Guid IntentId,
    string CheckoutUrl,
    string Title,
    long Amount,
    string Currency);

public record PaymentStatusInquiryDto(
    string Reference,
    string Status,
    bool IsPaid,
    string? ProviderReference,
    string Message,
    DateTime CheckedAtUtc)
{
    public string TransactionId => Reference;
}

public record PaymentRiskEvidenceDto(
    Guid Id,
    Guid RiskCaseId,
    string FileName,
    string MimeType,
    long FileSizeBytes,
    DateTime SubmittedAtUtc);

public record PaymentRiskCaseDto(
    Guid Id,
    Guid MerchantId,
    Guid? PaymentIntentId,
    string CaseType,
    string Status,
    string? Description,
    DateTime? DeadlineUtc,
    string? ResolutionNote,
    DateTime? ResolvedAtUtc,
    IReadOnlyList<PaymentRiskEvidenceDto> Evidences,
    DateTime CreatedAtUtc);

public record PaymentSettlementBatchDto(
    Guid Id,
    Guid MerchantId,
    string BatchReference,
    DateTime PeriodStartUtc,
    DateTime PeriodEndUtc,
    long GrossAmountMinorUnits,
    long FeeAmountMinorUnits,
    long NetAmountMinorUnits,
    string Currency,
    int ItemCount,
    DateTime CreatedAtUtc);

public record PaymentSettlementBatchItemDto(
    string BatchReference,
    string Period,
    DateTime DisbursedAtUtc,
    int TransactionsCount,
    long GrossAmountMinorUnits,
    long FeeAmountMinorUnits,
    long NetAmountMinorUnits,
    string Status,
    string Destination,
    string BankReference);
public record PaymentLedgerBalanceDto(
    Guid MerchantId,
    long TotalCredits,
    long TotalDebits,
    long AvailableBalance,
    string Currency,
    int TotalSettledTransactions);

public record PaymentLedgerEntryDto(
    Guid Id,
    Guid AccountId,
    string AccountType,
    Guid? TransactionId,
    long Amount,
    string Currency,
    string EntryType,
    string? Description,
    DateTime CreatedAtUtc);

public record CreatePaymentRefundRequestDto(
    long Amount,
    string? Reason = null);

public record PaymentRefundDto(
    Guid Id,
    Guid PaymentIntentId,
    Guid MerchantId,
    long Amount,
    string Currency,
    string Status,
    string? Reason,
    long TotalRefunded,
    long RemainingBalance,
    DateTime CreatedAtUtc);

public record PaymentPayoutDto(
    Guid Id,
    Guid MerchantId,
    long Amount,
    string Currency,
    string Status,
    string? DestinationType,
    string? DestinationRef,
    string? BankFileReference,
    string? FailureReason,
    DateTime CreatedAtUtc);

public record CreateMerchantPayoutRequestDto(
    long Amount,
    string Currency,
    string DestinationType,
    string DestinationRef,
    string? Description = null);

public record PaymentResendReceiptRequestDto(
    string? OverridePhone = null,
    string? OverrideEmail = null);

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

/// <summary>One page of payment links as the Payment API returns it (PagedResult on that side).</summary>
public record PaymentLinkPage(int Page, int PageSize, int TotalCount, int TotalPages, IReadOnlyList<PaymentLinkDto>? Items);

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

public record PaymentLinkLineItemRequestDto(
    string Label,
    long AmountMinorUnits,
    int Quantity = 1);

public record PaymentLinkInviteRequestDto(
    string? Name = null,
    string? Email = null,
    string? Phone = null);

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

public record PaymentLinkStatusRequestDto(
    string Status = "active");

public record PaymentProviderVolumeDto(
    string ProviderCode,
    long Volume,
    long FeeAmount,
    int TransactionCount,
    double PercentageShare);

public record PaymentFinancialSummaryDto(
    Guid MerchantId,
    long GrossProcessedVolume,
    long TotalPlatformFees,
    long NetSettledAmount,
    long TotalRefundedAmount,
    long AvailableBalance,
    int TotalTransactionsCount,
    int SuccessfulCount,
    int FailedCount,
    int RefundCount,
    string Currency,
    DateTime FromUtc,
    DateTime ToUtc,
    IReadOnlyList<PaymentProviderVolumeDto> ProviderBreakdown);

public record PaymentSettlementCalculationDto(
    Guid MerchantId,
    string Currency,
    DateTime CutoffTimeUtc,
    long GrossSettledVolume,
    long PlatformFees,
    long TotalRefunds,
    long TotalPayoutsDisbursed,
    long TotalPayoutsPending,
    long SettleableBalance,
    long CurrentLedgerBalance,
    int SettledTransactionCount,
    int RefundCount,
    int PayoutCount);

public class PaymentApiClient(HttpClient httpClient, ILogger<PaymentApiClient> logger) : IPaymentApiClient
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters =
        {
            new JsonStringEnumConverter(),
            new FlexibleStringConverter()
        }
    };

    public async Task<PaymentLedgerBalanceDto> GetMerchantBalanceAsync(
        Guid merchantId,
        string currency = "ETB",
        CancellationToken ct = default)
    {
        return await GetAsync<PaymentLedgerBalanceDto>(
            $"api/v1/payments/ledger/merchants/{merchantId}/balance?currency={Uri.EscapeDataString(currency)}", ct);
    }

    public async Task<IReadOnlyList<PaymentLedgerEntryDto>> GetMerchantEntriesAsync(
        Guid merchantId,
        int limit = 50,
        CancellationToken ct = default)
    {
        try
        {
            return await GetAsync<IReadOnlyList<PaymentLedgerEntryDto>>(
                $"api/v1/payments/ledger/merchants/{merchantId}/entries?limit={limit}", ct);
        }
        catch (DomainException ex) when (ex.StatusCode == 404)
        {
            // No ledger entries yet for this merchant.
            return Array.Empty<PaymentLedgerEntryDto>();
        }
    }

    public async Task<PagedResult<PaymentIntentSummaryDto>> GetMerchantIntentsAsync(
        Guid merchantId,
        string? status = null,
        DateTime? from = null,
        DateTime? to = null,
        string? search = null,
        int page = 1,
        int pageSize = 20,
        string? provider = null,
        string? paymentMethod = null,
        string? sortBy = null,
        string? sortDir = null,
        CancellationToken ct = default)
    {
        try
        {
            var query = new List<string>
            {
                $"page={page}",
                $"pageSize={pageSize}"
            };
            if (!string.IsNullOrWhiteSpace(status)) query.Add($"status={Uri.EscapeDataString(status)}");
            if (from is { } f) query.Add($"from={Uri.EscapeDataString(f.ToString("O"))}");
            if (to is { } t) query.Add($"to={Uri.EscapeDataString(t.ToString("O"))}");
            if (!string.IsNullOrWhiteSpace(search)) query.Add($"search={Uri.EscapeDataString(search)}");
            if (!string.IsNullOrWhiteSpace(provider)) query.Add($"provider={Uri.EscapeDataString(provider)}");
            if (!string.IsNullOrWhiteSpace(paymentMethod)) query.Add($"paymentMethod={Uri.EscapeDataString(paymentMethod)}");
            if (!string.IsNullOrWhiteSpace(sortBy)) query.Add($"sortBy={Uri.EscapeDataString(sortBy)}");
            if (!string.IsNullOrWhiteSpace(sortDir)) query.Add($"sortDir={Uri.EscapeDataString(sortDir)}");

            return await GetAsync<PagedResult<PaymentIntentSummaryDto>>(
                $"api/v1/payments/merchants/{merchantId}/transactions?{string.Join("&", query)}", ct);
        }
        catch (Exception)
        {
            throw;
        }
    }

    public async Task<PagedResult<MerchantCustomerListItemDto>> GetMerchantCustomersAsync(
        Guid merchantId,
        string? search = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 20,
        CancellationToken ct = default)
    {
        var query = new List<string>
        {
            $"page={page}",
            $"pageSize={pageSize}"
        };
        if (!string.IsNullOrWhiteSpace(search)) query.Add($"search={Uri.EscapeDataString(search)}");
        if (!string.IsNullOrWhiteSpace(sortBy)) query.Add($"sortBy={Uri.EscapeDataString(sortBy)}");
        if (!string.IsNullOrWhiteSpace(sortDir)) query.Add($"sortDir={Uri.EscapeDataString(sortDir)}");

        return await GetAsync<PagedResult<MerchantCustomerListItemDto>>(
            $"api/v1/payments/merchants/{merchantId}/customers?{string.Join("&", query)}", ct);
    }

    public async Task<IReadOnlyList<PaymentRefundDto>> GetRefundsForMerchantAsync(
        Guid merchantId,
        int limit = 50,
        CancellationToken ct = default)
    {
        try
        {
            return await GetAsync<IReadOnlyList<PaymentRefundDto>>(
                $"api/v1/payments/refunds/merchants/{merchantId}?limit={limit}", ct);
        }
        catch (DomainException ex) when (ex.StatusCode == 404)
        {
            return Array.Empty<PaymentRefundDto>();
        }
    }

    public async Task<PaymentRefundDto> CreateRefundAsync(
        Guid paymentIntentId,
        long amount,
        string? reason = null,
        CancellationToken ct = default)
    {
        var payload = new { amount, reason };
        return await PostAsync<object, PaymentRefundDto>(
            $"api/v1/payments/intents/{paymentIntentId}/refunds", payload, ct);
    }

    public async Task<IReadOnlyList<PaymentRefundDto>> GetRefundsForIntentAsync(
        Guid paymentIntentId,
        CancellationToken ct = default)
    {
        try
        {
            return await GetAsync<IReadOnlyList<PaymentRefundDto>>(
                $"api/v1/payments/intents/{paymentIntentId}/refunds", ct);
        }
        catch (DomainException ex) when (ex.StatusCode == 404)
        {
            return Array.Empty<PaymentRefundDto>();
        }
    }

    public async Task<IReadOnlyList<PaymentPayoutDto>> GetMerchantPayoutsAsync(
        Guid merchantId,
        int limit = 50,
        CancellationToken ct = default)
    {
        try
        {
            return await GetAsync<IReadOnlyList<PaymentPayoutDto>>(
                $"api/v1/payments/payouts/merchants/{merchantId}?limit={limit}", ct);
        }
        catch (DomainException ex) when (ex.StatusCode == 404)
        {
            return Array.Empty<PaymentPayoutDto>();
        }
    }

    public async Task<PaymentPayoutDto> RequestPayoutAsync(
        Guid merchantId,
        long amount,
        string currency,
        string destinationType,
        string destinationRef,
        string? description = null,
        CancellationToken ct = default,
        string? idempotencyKey = null)
    {
        var payload = new
        {
            merchantId,
            amount,
            currency,
            destinationType,
            destinationRef,
            description,
            idempotencyKey
        };
        return await PostAsync<object, PaymentPayoutDto>(
            $"api/v1/payments/payouts/merchants/{merchantId}", payload, ct);
    }

    public async Task<PaymentFinancialSummaryDto?> GetMerchantFinancialSummaryAsync(
        Guid merchantId,
        DateTime? fromUtc = null,
        DateTime? toUtc = null,
        CancellationToken ct = default)
    {
        var url = $"api/v1/payments/reports/merchants/{merchantId}/summary";
        var queryParams = new List<string>();
        if (fromUtc.HasValue) queryParams.Add($"from={Uri.EscapeDataString(fromUtc.Value.ToString("O"))}");
        if (toUtc.HasValue) queryParams.Add($"to={Uri.EscapeDataString(toUtc.Value.ToString("O"))}");
        if (queryParams.Count > 0) url += "?" + string.Join("&", queryParams);

        try
        {
            return await GetAsync<PaymentFinancialSummaryDto>(url, ct);
        }
        catch (DomainException ex) when (ex.StatusCode == 404)
        {
            return null;
        }
    }

    public async Task<PaymentSettlementCalculationDto> CalculateSettlementAsync(
        Guid merchantId,
        DateTime? cutoffTimeUtc = null,
        string currency = "ETB",
        CancellationToken ct = default)
    {
        var url = $"api/v1/payments/settlements/merchants/{merchantId}/calculate?currency={Uri.EscapeDataString(currency)}";
        if (cutoffTimeUtc.HasValue)
        {
            url += $"&cutoffTimeUtc={Uri.EscapeDataString(cutoffTimeUtc.Value.ToString("O"))}";
        }

        return await PostAsync<object, PaymentSettlementCalculationDto>(url, new { }, ct);
    }

    public async Task<bool> ResendReceiptAsync(
        Guid intentId,
        string? overridePhone = null,
        string? overrideEmail = null,
        CancellationToken ct = default)
    {
        var url = $"api/v1/payments/notifications/receipts/intents/{intentId}";
        try
        {
            var payload = new { overridePhone, overrideEmail };
            await PostAsync<object, object>(url, payload, ct);
            return true;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not resend receipt for intent {IntentId}", intentId);
            return false;
        }
    }

    public async Task<IReadOnlyList<PaymentLinkDto>> GetPaymentLinksAsync(
        Guid merchantId,
        CancellationToken ct = default)
    {
        // The Payment API returns pages ({ items, totalPages, ... }, at most 100 per page); the portal
        // shows the whole list, so collect every page.
        const int pageSize = 100;
        const int maxPages = 50;
        var links = new List<PaymentLinkDto>();
        try
        {
            for (var page = 1; page <= maxPages; page++)
            {
                var result = await GetAsync<PaymentLinkPage>(
                    $"api/v1/payments/payment-links/merchants/{merchantId}?page={page}&pageSize={pageSize}", ct);
                links.AddRange(result.Items ?? []);
                if (result.Items is null || result.Items.Count < pageSize || page >= result.TotalPages)
                {
                    break;
                }
            }

            return links;
        }
        catch (DomainException ex) when (ex.StatusCode == 404)
        {
            return Array.Empty<PaymentLinkDto>();
        }
    }

    public async Task<PaymentLinkDto?> GetPaymentLinkAsync(
        Guid merchantId,
        Guid paymentLinkId,
        CancellationToken ct = default)
    {
        return await GetAsync<PaymentLinkDto?>(
            $"api/v1/payments/payment-links/merchants/{merchantId}/{paymentLinkId}", ct);
    }

    public async Task<PaymentLinkDto> CreatePaymentLinkAsync(
        Guid merchantId,
        CreatePaymentLinkRequestDto request,
        CancellationToken ct = default)
    {
        return await PostAsync<CreatePaymentLinkRequestDto, PaymentLinkDto>(
            $"api/v1/payments/payment-links/merchants/{merchantId}", request, ct);
    }

    public async Task<PaymentLinkDto> UpdatePaymentLinkStatusAsync(
        Guid merchantId,
        Guid paymentLinkId,
        string status,
        CancellationToken ct = default)
    {
        var payload = new { status };
        return await PostAsync<object, PaymentLinkDto>(
            $"api/v1/payments/payment-links/merchants/{merchantId}/{paymentLinkId}/status", payload, ct);
    }


    public async Task<PaymentIntentLookupDto?> GetPaymentIntentAsync(
        Guid intentId,
        CancellationToken ct = default)
    {
        try
        {
            return await GetAsync<PaymentIntentLookupDto>($"api/v1/payments/intents/{intentId}", ct);
        }
        catch (DomainException ex) when (ex.StatusCode == 404)
        {
            return null;
        }
    }

    public async Task<PaymentLinkCheckoutDto> OpenPaymentLinkCheckoutAsync(
        string slug,
        CancellationToken ct = default)
    {
        return await PostAsync<object, PaymentLinkCheckoutDto>(
            $"api/v1/payments/payment-links/{Uri.EscapeDataString(slug)}/checkout", new { }, ct);
    }

    public async Task<PaymentStatusInquiryDto?> InquirePaymentStatusAsync(
        Guid merchantId,
        string paymentRefOrId,
        CancellationToken ct = default)
    {
        try
        {
            return await GetAsync<PaymentStatusInquiryDto>(
                $"api/v1/payments/status/{Uri.EscapeDataString(paymentRefOrId)}?merchantId={merchantId}", ct);
        }
        catch (DomainException ex) when (ex.StatusCode == 404)
        {
            return null;
        }
    }

    public async Task<PagedResult<PaymentSettlementBatchDto>> GetSettlementBatchesAsync(
        Guid merchantId,
        int page = 1,
        int pageSize = 20,
        CancellationToken ct = default)
    {
        try
        {
            return await GetAsync<PagedResult<PaymentSettlementBatchDto>>(
                $"api/v1/payments/settlements/batches/merchants/{merchantId}?page={page}&pageSize={pageSize}", ct);
        }
        catch (DomainException ex) when (ex.StatusCode == 404)
        {
            return new PagedResult<PaymentSettlementBatchDto>(page, pageSize, 0, 0, Array.Empty<PaymentSettlementBatchDto>());
        }
    }

    public async Task<PagedResult<PaymentRiskCaseDto>> GetMerchantRiskCasesAsync(
        Guid merchantId,
        int page = 1,
        int pageSize = 20,
        CancellationToken ct = default)
    {
        try
        {
            return await GetAsync<PagedResult<PaymentRiskCaseDto>>(
                $"api/v1/payments/risk/cases/merchants/{merchantId}?page={page}&pageSize={pageSize}", ct);
        }
        catch (DomainException ex) when (ex.StatusCode == 404)
        {
            return new PagedResult<PaymentRiskCaseDto>(page, pageSize, 0, 0, Array.Empty<PaymentRiskCaseDto>());
        }
    }

    public async Task<PaymentRiskEvidenceDto> SubmitRiskCaseEvidenceAsync(
        Guid caseId,
        Guid merchantId,
        Stream fileStream,
        string fileName,
        string contentType,
        CancellationToken ct = default)
    {
        return await SendAsync<PaymentRiskEvidenceDto>(async () =>
        {
            var content = new MultipartFormDataContent();
            var streamContent = new StreamContent(fileStream);
            if (!string.IsNullOrWhiteSpace(contentType))
            {
                streamContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);
            }
            content.Add(streamContent, "file", fileName);

            return await httpClient.PostAsync(
                $"api/v1/payments/risk/cases/{caseId}/evidence?merchantId={merchantId}",
                content,
                ct);
        }, ct);
    }

    public async Task<TResponse> GetAsync<TResponse>(string endpoint, CancellationToken ct = default)
    {
        return await SendAsync<TResponse>(() => httpClient.GetAsync(endpoint, ct), ct);
    }

    public async Task<TResponse> PostAsync<TRequest, TResponse>(
        string endpoint,
        TRequest request,
        CancellationToken ct = default)
    {
        return await SendAsync<TResponse>(() => httpClient.PostAsJsonAsync(endpoint, request, JsonOptions, ct), ct);
    }

    private async Task<TResponse> SendAsync<TResponse>(
        Func<Task<HttpResponseMessage>> sendRequest,
        CancellationToken ct)
    {
        HttpResponseMessage response;
        try
        {
            response = await sendRequest();
        }
        catch (HttpRequestException ex)
        {
            logger.LogError(ex, "Failed to reach Payment service at {BaseAddress}", httpClient.BaseAddress);
            throw new DomainException(503, "payment.unavailable", "Payment service is currently unreachable. Please ensure Payment.Api (port 7094) is running.");
        }

        var contentString = await response.Content.ReadAsStringAsync(ct);

        if (!response.IsSuccessStatusCode)
        {
            throw HandleErrorResponse(response.StatusCode, contentString);
        }

        return UnwrapAndDeserialize<TResponse>(contentString);
    }

    private DomainException HandleErrorResponse(System.Net.HttpStatusCode statusCode, string content)
    {
        logger.LogWarning("Payment service call failed with status {StatusCode}: {Body}", statusCode, content);

        try
        {
            using var doc = JsonDocument.Parse(content);
            var root = doc.RootElement;
            string? code = root.TryGetProperty("code", out var c) ? c.GetString() : null;
            string? detail = root.TryGetProperty("detail", out var d)
                ? d.GetString()
                : root.TryGetProperty("title", out var t) ? t.GetString() : null;

            if (string.IsNullOrWhiteSpace(detail) && root.TryGetProperty("error", out var err) && err.ValueKind == JsonValueKind.Object)
            {
                if (err.TryGetProperty("code", out var ec)) code = ec.GetString();
                if (err.TryGetProperty("message", out var em)) detail = em.GetString();
            }

            if (!string.IsNullOrWhiteSpace(detail))
            {
                return new DomainException((int)statusCode, code ?? "payment.error", detail);
            }
        }
        catch (JsonException)
        {
        }

        return new DomainException((int)statusCode, "payment.error", $"Payment service call failed ({statusCode}).");
    }

    private TResponse UnwrapAndDeserialize<TResponse>(string content)
    {
        try
        {
            using var doc = JsonDocument.Parse(content);
            var root = doc.RootElement;
            var target = root.TryGetProperty("data", out var d) && d.ValueKind != JsonValueKind.Null ? d : root;

            var result = JsonSerializer.Deserialize<TResponse>(target.GetRawText(), JsonOptions);
            if (result is null)
            {
                throw new DomainException(500, "payment.invalid_response", $"Payment service returned empty payload for {typeof(TResponse).Name}.");
            }
            return result;
        }
        catch (Exception ex) when (ex is not DomainException)
        {
            logger.LogError(ex, "Failed to parse Payment service response: {Body}", content);
            throw new DomainException(500, "payment.invalid_response", $"Failed to parse response from Payment service: {ex.Message}");
        }
    }
}

public record PaymentIntentSummaryDto
{
    public Guid Id { get; init; }
    public Guid MerchantId { get; init; }
    public string? TransactionReference { get; init; }
    public string? OrderReference { get; init; }
    public string? Description { get; init; }
    public long Amount { get; init; }
    public string Currency { get; init; } = "ETB";
    public string Status { get; init; } = string.Empty;
    public string? PaymentMethod { get; init; }
    public string? ProviderCode { get; init; }
    public string? PreferredProvider { get; init; }
    public string? CustomerName { get; init; }
    public string? CustomerEmailMasked { get; init; }
    public string? CustomerPhoneMasked { get; init; }
    public DateTime CreatedAtUtc { get; init; }
    public DateTime? CompletedAtUtc { get; init; }
    public DateTime? ExpiresAtUtc { get; init; }
}

public record MerchantCustomerListItemDto
{
    public Guid Id { get; init; }
    public Guid MerchantId { get; init; }
    public string? Name { get; init; }
    public string? MaskedEmail { get; init; }
    public string? MaskedPhone { get; init; }
    public int TransactionCount { get; init; }
    public long TotalAmount { get; init; }
    public string Currency { get; init; } = "ETB";
    public DateTime? LastTransactionAtUtc { get; init; }
}
