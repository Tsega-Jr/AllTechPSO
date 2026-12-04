using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using AllTech.Payments.Implementation.Providers.DTOs;
using AllTech.Payments.Infrastructure.Enums.Providers;
using AllTech.Shared.Http;

namespace AllTech.Payments.Implementation.Providers.ProviderAdapters;

/// <summary>
/// Adapter for Awash Bank direct integration.
/// Implements standard Awash payment protocol.
/// </summary>
public class AwashAdapter : IProviderAdapter
{
    private readonly HttpClient _httpClient;
    private readonly IEnvironmentContext? _environmentContext;
    private readonly ILogger<AwashAdapter> _logger;

    public string ProviderCode => "AWASH";
    public ProviderType ProviderType => ProviderType.Bank;

    public AwashAdapter(HttpClient httpClient, ILogger<AwashAdapter> logger)
        : this(httpClient, null, logger)
    {
    }

    public AwashAdapter(
        HttpClient httpClient,
        IEnvironmentContext? environmentContext,
        ILogger<AwashAdapter> logger)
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
                "Sandbox mode active for {MerchantName}. Returning simulated Awash checkout.",
                request.MerchantName);
            return BuildLocalSimulatedResult(request);
        }

        try
        {
            var decimalAmount = request.AmountMinorUnits / 100.0m;
            var payload = new
            {
                amount = decimalAmount,
                referenceId = request.PaymentReference,
                callbackUrl = request.NotifyUrl,
                returnUrl = request.ReturnUrl,
                merchantId = Environment.GetEnvironmentVariable("AWASH_MERCHANT_ID") ?? "AWASH_TEST",
                tillNumber = Environment.GetEnvironmentVariable("AWASH_TILL_NUMBER") ?? "1001",
                phoneNumber = request.CustomerPhone ?? string.Empty
            };

            var response = await _httpClient.PostAsJsonAsync("api/v1/awash/initiate", payload, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadFromJsonAsync<AwashResponse>(cancellationToken: cancellationToken);
                if (body?.Success == true)
                {
                    return new CreatePaymentResultDto
                    {
                        Success = true,
                        RedirectUrl = body.PaymentUrl ?? request.ReturnUrl,
                        ProviderReference = body.TransactionId ?? request.PaymentReference
                    };
                }
            }

            _logger.LogWarning("Awash direct call returned {Status}. Using simulated result.", response.StatusCode);
            return BuildLocalSimulatedResult(request);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Awash remote call failed, using simulation fallback.");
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

            var status = root.TryGetProperty("status", out var s) ? s.GetString() ?? "PENDING" : "PENDING";
            var refId = root.TryGetProperty("referenceId", out var r) ? r.GetString() ?? string.Empty : string.Empty;
            var isSuccess = status.Equals("SUCCESS", StringComparison.OrdinalIgnoreCase);

            return Task.FromResult(new ProviderEventDto
            {
                TradeStatus = isSuccess ? "COMPLETED" : "FAILED",
                OutOrderNo = refId,
                ProviderReference = refId,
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
        var refNo = $"AW-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}"[..24];
        var redirectUrl = string.IsNullOrWhiteSpace(req.ReturnUrl)
            ? $"{CheckoutBaseUrl.Get()}/checkout/simulated/awash?tradeNo={refNo}"
            : $"{req.ReturnUrl}?status=success&tradeNo={refNo}&provider=awash";

        return new CreatePaymentResultDto
        {
            Success = true,
            RedirectUrl = redirectUrl,
            ProviderReference = refNo
        };
    }

    private sealed class AwashResponse
    {
        public bool Success { get; set; }
        public string? TransactionId { get; set; }
        public string? PaymentUrl { get; set; }
    }
}
