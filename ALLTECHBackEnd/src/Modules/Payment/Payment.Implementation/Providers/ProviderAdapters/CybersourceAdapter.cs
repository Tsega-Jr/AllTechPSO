using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using AllTech.Payments.Implementation.Providers.DTOs;
using AllTech.Payments.Infrastructure.Enums.Providers;
using AllTech.Shared.Http;

namespace AllTech.Payments.Implementation.Providers.ProviderAdapters;

/// <summary>
/// Adapter for Cybersource Secure Acceptance (Debit / Credit Cards - Visa, Mastercard).
/// Implements standard Cybersource Secure Acceptance protocol.
/// </summary>
public class CybersourceAdapter : IProviderAdapter
{
    private readonly HttpClient _httpClient;
    private readonly IEnvironmentContext? _environmentContext;
    private readonly ILogger<CybersourceAdapter> _logger;

    public string ProviderCode => "CYBERSOURCE";
    public ProviderType ProviderType => ProviderType.Card;

    public CybersourceAdapter(HttpClient httpClient, ILogger<CybersourceAdapter> logger)
        : this(httpClient, null, logger)
    {
    }

    public CybersourceAdapter(
        HttpClient httpClient,
        IEnvironmentContext? environmentContext,
        ILogger<CybersourceAdapter> logger)
    {
        _httpClient = httpClient;
        _environmentContext = environmentContext;
        _logger = logger;
    }

    public Task<CreatePaymentResultDto> CreatePaymentAsync(
        CreatePaymentRequestDto request,
        CancellationToken cancellationToken = default)
    {
        if (request.AmountMinorUnits <= 0)
        {
            return Task.FromResult(new CreatePaymentResultDto
            {
                Success = false,
                ErrorMessage = "Payment amount must be greater than zero."
            });
        }

        // Live card acceptance is not integrated yet. Fail closed rather than
        // report a payment as accepted; only sandbox gets the simulated flow.
        if (!IsSandbox)
        {
            _logger.LogWarning("Cybersource live integration is not configured; refusing live payment {Ref}.", request.PaymentReference);
            return Task.FromResult(new CreatePaymentResultDto
            {
                Success = false,
                ErrorMessage = "Cybersource live payments are not available yet."
            });
        }

        var tradeNo = $"CS-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}"[..24];
        var decimalAmount = (request.AmountMinorUnits / 100.0m).ToString("F2");

        _logger.LogInformation(
            "Cybersource acceptance initialized for order {Ref}, amount {Amount} {Currency}.",
            request.PaymentReference, decimalAmount, request.Currency);

        var redirectUrl = string.IsNullOrWhiteSpace(request.ReturnUrl)
            ? $"{CheckoutBaseUrl.Get()}/checkout/simulated/card?tradeNo={tradeNo}"
            : $"{request.ReturnUrl}?status=success&tradeNo={tradeNo}&provider=cybersource";

        return Task.FromResult(new CreatePaymentResultDto
        {
            Success = true,
            RedirectUrl = redirectUrl,
            ProviderReference = tradeNo
        });
    }

    public Task<ProviderPaymentStatusDto> QueryPaymentAsync(
        string providerReference,
        CancellationToken cancellationToken = default)
    {
        // Live status cannot be confirmed until the Cybersource integration exists.
        return Task.FromResult(new ProviderPaymentStatusDto
        {
            IsPaid = IsSandbox,
            ProviderReference = providerReference,
            RawStatus = IsSandbox ? "COMPLETED" : "NOT_CONFIGURED"
        });
    }

    private bool IsSandbox => _environmentContext?.IsSandbox == true;

    public Task<ProviderEventDto> ParseWebhookAsync(
        string rawBody,
        IHeaderDictionary headers,
        CancellationToken cancellationToken = default)
    {
        try
        {
            using var doc = JsonDocument.Parse(rawBody);
            var root = doc.RootElement;

            // A missing decision is not an acceptance: only an explicit ACCEPT may complete a payment.
            var decision = root.TryGetProperty("decision", out var d) ? d.GetString() ?? "UNKNOWN" : "UNKNOWN";
            var refNo = root.TryGetProperty("reference_number", out var r) ? r.GetString() ?? string.Empty : string.Empty;
            var isAccept = decision.Equals("ACCEPT", StringComparison.OrdinalIgnoreCase);

            return Task.FromResult(new ProviderEventDto
            {
                TradeStatus = isAccept ? "COMPLETED" : decision.Equals("UNKNOWN", StringComparison.OrdinalIgnoreCase) ? "UNKNOWN" : "FAILED",
                OutOrderNo = refNo,
                ProviderReference = refNo,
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

    public static string SignFields(IDictionary<string, string> fields, string secretKey)
    {
        var sorted = fields.OrderBy(kv => kv.Key).Select(kv => $"{kv.Key}={kv.Value}");
        var dataToSign = string.Join(",", sorted);
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secretKey));
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(dataToSign));
        return Convert.ToBase64String(hash);
    }
}
