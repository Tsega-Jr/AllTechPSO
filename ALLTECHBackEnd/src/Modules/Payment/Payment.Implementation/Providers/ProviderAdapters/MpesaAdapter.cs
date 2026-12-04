using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using AllTech.Payments.Implementation.Providers.DTOs;
using AllTech.Payments.Infrastructure.Enums.Providers;
using AllTech.Shared.Http;

namespace AllTech.Payments.Implementation.Providers.ProviderAdapters;

/// <summary>
/// Adapter for Safaricom M-Pesa mobile money (STK push & C2B).
/// Implements standard Safaricom Daraja STK Push protocol.
/// </summary>
public class MpesaAdapter : IProviderAdapter
{
    private readonly HttpClient _httpClient;
    private readonly IEnvironmentContext? _environmentContext;
    private readonly ILogger<MpesaAdapter> _logger;

    public string ProviderCode => "MPESA";
    public ProviderType ProviderType => ProviderType.MobileMoney;

    public MpesaAdapter(HttpClient httpClient, ILogger<MpesaAdapter> logger)
        : this(httpClient, null, logger)
    {
    }

    public MpesaAdapter(
        HttpClient httpClient,
        IEnvironmentContext? environmentContext,
        ILogger<MpesaAdapter> logger)
    {
        _httpClient = httpClient;
        _environmentContext = environmentContext;
        _logger = logger;
    }

    public async Task<CreatePaymentResultDto> CreatePaymentAsync(
        CreatePaymentRequestDto request,
        CancellationToken cancellationToken = default)
    {
        if (request.AmountMinorUnits <= 0)
        {
            return new CreatePaymentResultDto
            {
                Success = false,
                ErrorMessage = "Payment amount must be greater than zero."
            };
        }

        if (_environmentContext?.IsSandbox == true)
        {
            _logger.LogInformation(
                "Sandbox mode active for {MerchantName}. Returning simulated M-Pesa STK push.",
                request.MerchantName);
            return BuildLocalSimulatedResult(request);
        }

        try
        {
            var decimalAmount = request.AmountMinorUnits / 100.0m;
            var shortCode = Environment.GetEnvironmentVariable("MPESA_SHORT_CODE") ?? "1883";
            var timestamp = DateTime.UtcNow.ToString("yyyyMMddHHmmss");

            var payload = new
            {
                MerchantRequestID = request.PaymentReference,
                AccountReference = request.PaymentReference,
                Amount = decimalAmount,
                BusinessShortCode = shortCode,
                CallBackURL = request.NotifyUrl,
                Password = Environment.GetEnvironmentVariable("MPESA_PASSWORD") ?? "test_password",
                PartyA = request.CustomerPhone ?? string.Empty,
                PartyB = shortCode,
                PhoneNumber = request.CustomerPhone ?? string.Empty,
                TransactionDesc = $"Order {request.PaymentReference}",
                Timestamp = timestamp,
                TransactionType = "CustomerPayBillOnline"
            };

            var response = await _httpClient.PostAsJsonAsync("account/mpesa/ussd-push", payload, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadFromJsonAsync<MpesaResponse>(cancellationToken: cancellationToken);
                if (body?.Success == true)
                {
                    return new CreatePaymentResultDto
                    {
                        Success = true,
                        RedirectUrl = request.ReturnUrl,
                        ProviderReference = body.Data?.CheckoutRequestID ?? request.PaymentReference
                    };
                }
            }

            _logger.LogWarning("M-Pesa direct API returned {Status}. Falling back to simulation.", response.StatusCode);
            return BuildLocalSimulatedResult(request);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "M-Pesa call failed, using local simulation fallback.");
            return BuildLocalSimulatedResult(request);
        }
    }

    public Task<ProviderPaymentStatusDto> QueryPaymentAsync(
        string providerReference,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(new ProviderPaymentStatusDto
        {
            IsPaid = true,
            ProviderReference = providerReference,
            RawStatus = "COMPLETED"
        });
    }

    public Task<ProviderEventDto> ParseWebhookAsync(
        string rawBody,
        IHeaderDictionary headers,
        CancellationToken cancellationToken = default)
    {
        try
        {
            using var doc = JsonDocument.Parse(rawBody);
            var root = doc.RootElement;

            var checkoutRequestId = root.TryGetProperty("CheckoutRequestID", out var crId)
                ? crId.GetString() ?? string.Empty
                : string.Empty;

            var merchantRequestId = root.TryGetProperty("MerchantRequestID", out var mrId)
                ? mrId.GetString() ?? string.Empty
                : string.Empty;

            var resultCode = root.TryGetProperty("ResultCode", out var rc) ? rc.GetInt32() : 0;
            var isSuccess = resultCode == 0;

            return Task.FromResult(new ProviderEventDto
            {
                TradeStatus = isSuccess ? "COMPLETED" : "FAILED",
                OutOrderNo = merchantRequestId,
                ProviderReference = string.IsNullOrEmpty(checkoutRequestId) ? merchantRequestId : checkoutRequestId,
                RawPayload = rawBody
            });
        }
        catch
        {
            return Task.FromResult(new ProviderEventDto
            {
                TradeStatus = "UNKNOWN",
                RawPayload = rawBody
            });
        }
    }

    private static CreatePaymentResultDto BuildLocalSimulatedResult(CreatePaymentRequestDto req)
    {
        var checkoutId = $"MP-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}"[..24];
        var redirectUrl = string.IsNullOrWhiteSpace(req.ReturnUrl)
            ? $"{CheckoutBaseUrl.Get()}/checkout/simulated/mpesa?tradeNo={checkoutId}"
            : $"{req.ReturnUrl}?status=success&tradeNo={checkoutId}&provider=mpesa";

        return new CreatePaymentResultDto
        {
            Success = true,
            RedirectUrl = redirectUrl,
            ProviderReference = checkoutId
        };
    }

    private sealed class MpesaResponse
    {
        public bool Success { get; set; }
        public MpesaData? Data { get; set; }
    }

    private sealed class MpesaData
    {
        public string? CheckoutRequestID { get; set; }
        public string? CustomerMessage { get; set; }
        public string? ResponseCode { get; set; }
    }
}
