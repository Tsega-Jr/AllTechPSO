using System;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using AllTech.Payments.Implementation.Providers.DTOs;
using AllTech.Payments.Implementation.Providers.Telebirr;
using AllTech.Payments.Implementation.Services;
using AllTech.Payments.Infrastructure.Enums.Providers;
using AllTech.Shared.Http;

namespace AllTech.Payments.Implementation.Providers.ProviderAdapters;

/// <summary>
/// Telebirr adapter (PAY-03-T01). Real integration: RSA/SHA-256-signed
/// payloads (see <see cref="TelebirrRsaSigner"/>) and normalized callback
/// statuses (see <see cref="TelebirrStatusMap"/>).
/// <para>
/// Failure semantics are honest by design: provider errors, timeouts and
/// missing configuration are reported as failures with error codes —
/// success is NEVER fabricated. A simulated checkout is returned only in a
/// sandbox environment (the hosted checkout demo), never in production.
/// </para>
/// </summary>
public class TelebirrAdapter : IProviderAdapter
{
    private readonly HttpClient _httpClient;
    private readonly TelebirrOptions _options;
    private readonly TelebirrRsaSigner _signer;
    private readonly IEnvironmentContext? _environmentContext;
    private readonly ILogger<TelebirrAdapter> _logger;

    public string ProviderCode => "TELEBIRR";
    public ProviderType ProviderType => ProviderType.MobileMoney;

    /// <summary>Legacy two-argument constructor kept for existing tests.</summary>
    public TelebirrAdapter(HttpClient httpClient, ILogger<TelebirrAdapter> logger)
        : this(httpClient, new TelebirrOptions(), new TelebirrRsaSigner(new TelebirrOptions()), null, logger)
    {
    }

    /// <summary>Legacy (client, environment, logger) constructor kept for existing tests.</summary>
    public TelebirrAdapter(
        HttpClient httpClient,
        IEnvironmentContext? environmentContext,
        ILogger<TelebirrAdapter> logger)
        : this(httpClient, new TelebirrOptions(), new TelebirrRsaSigner(new TelebirrOptions()), environmentContext, logger)
    {
    }

    public TelebirrAdapter(
        HttpClient httpClient,
        TelebirrOptions options,
        TelebirrRsaSigner signer,
        IEnvironmentContext? environmentContext,
        ILogger<TelebirrAdapter> logger)
    {
        _httpClient = httpClient;
        _options = options;
        _signer = signer;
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

        // Sandbox-only simulation: the hosted checkout demo runs without live
        // provider credentials. Never active outside a sandbox environment.
        if (IsSandbox || request.IsSandbox)
        {
            _logger.LogInformation(
                "Sandbox mode: returning simulated Telebirr checkout for {Reference} without invoking the live API.",
                request.PaymentReference);
            return BuildLocalSimulatedResult(request);
        }

        if (!_options.IsConfigured || !_signer.CanSign)
        {
            _logger.LogError(
                "Telebirr invoked without signing credentials; refusing to send unsigned traffic for {Reference}.",
                request.PaymentReference);
            return new CreatePaymentResultDto
            {
                Success = false,
                ErrorCode = "telebirr.not_configured",
                ErrorMessage = "Telebirr credentials are not configured for this environment."
            };
        }

        var parameters = BuildCreateParameters(request);
        var signature = _signer.Sign(parameters);
        if (signature is null)
        {
            return new CreatePaymentResultDto
            {
                Success = false,
                ErrorCode = "telebirr.signing_failed",
                ErrorMessage = "Failed to sign the Telebirr payment request."
            };
        }

        var payload = new Dictionary<string, string>(parameters) { ["sign"] = signature };

        try
        {
            using var response = await _httpClient.PostAsJsonAsync(
                _options.CreatePath, payload, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "Telebirr create returned HTTP {Status} for {Reference}.",
                    response.StatusCode, request.PaymentReference);
                return new CreatePaymentResultDto
                {
                    Success = false,
                    ErrorCode = "provider.http_error",
                    ErrorMessage = $"Telebirr returned HTTP {(int)response.StatusCode}."
                };
            }

            var body = await response.Content.ReadFromJsonAsync<TelebirrResponse>(
                cancellationToken: cancellationToken);

            return new CreatePaymentResultDto
            {
                Success = body?.Code == 200,
                RedirectUrl = body?.Data?.ToPayUrl ?? string.Empty,
                ProviderReference = body?.Data?.TradeNo ?? string.Empty,
                ErrorCode = body?.Code == 200 ? null : $"telebirr.code_{body?.Code}",
                ErrorMessage = body?.Code == 200 ? null : "Telebirr declined the payment request."
            };
        }
        catch (TaskCanceledException) // includes HttpClient timeouts
        {
            _logger.LogWarning("Telebirr create timed out for {Reference}.", request.PaymentReference);
            return new CreatePaymentResultDto
            {
                Success = false,
                ErrorCode = "provider.timeout",
                ErrorMessage = "Telebirr did not respond in time. The payment status is unknown; no charge was fabricated."
            };
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "Telebirr create is unreachable for {Reference}.", request.PaymentReference);
            return new CreatePaymentResultDto
            {
                Success = false,
                ErrorCode = "provider.unreachable",
                ErrorMessage = "Telebirr is currently unreachable."
            };
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "Telebirr returned an unreadable response for {Reference}.", request.PaymentReference);
            return new CreatePaymentResultDto
            {
                Success = false,
                ErrorCode = "provider.invalid_response",
                ErrorMessage = "Telebirr returned a response that could not be read."
            };
        }
        catch (CryptographicException ex)
        {
            _logger.LogError(ex, "Telebirr signing failed for {Reference}.", request.PaymentReference);
            return new CreatePaymentResultDto
            {
                Success = false,
                ErrorCode = "telebirr.signing_failed",
                ErrorMessage = "Failed to sign the Telebirr payment request."
            };
        }
    }

    public async Task<ProviderPaymentStatusDto> QueryPaymentAsync(
        string providerReference,
        CancellationToken cancellationToken = default)
    {
        // Never fabricate a paid status. Without credentials the honest answer
        // is "not paid / unknown" — the caller keeps polling or reconciles.
        if (!_options.IsConfigured || !_signer.CanSign)
        {
            return new ProviderPaymentStatusDto
            {
                IsPaid = false,
                ProviderReference = providerReference,
                RawStatus = IsSandbox ? TelebirrStatusMap.Pending : "NOT_CONFIGURED"
            };
        }

        var parameters = new Dictionary<string, string>
        {
            ["appId"] = _options.AppId,
            ["outOrderNo"] = providerReference,
            ["timestamp"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString()
        };

        var signature = _signer.Sign(parameters);
        if (signature is null)
        {
            return new ProviderPaymentStatusDto
            {
                IsPaid = false,
                ProviderReference = providerReference,
                RawStatus = TelebirrStatusMap.Unknown
            };
        }

        var payload = new Dictionary<string, string>(parameters) { ["sign"] = signature };

        try
        {
            using var response = await _httpClient.PostAsJsonAsync(
                _options.QueryPath, payload, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                return new ProviderPaymentStatusDto
                {
                    IsPaid = false,
                    ProviderReference = providerReference,
                    RawStatus = TelebirrStatusMap.Unknown
                };
            }

            var body = await response.Content.ReadFromJsonAsync<TelebirrStatusResponse>(
                cancellationToken: cancellationToken);

            var canonical = TelebirrStatusMap.Normalize(body?.TradeStatus);

            return new ProviderPaymentStatusDto
            {
                IsPaid = TelebirrStatusMap.IsTerminalSuccess(canonical),
                ProviderReference = providerReference,
                RawStatus = canonical,
                PaidAmountMinorUnits = body?.PaidAmount is > 0 ? (long)(body.PaidAmount.Value * 100) : 0
            };
        }
        catch (Exception ex) when (ex is TaskCanceledException or HttpRequestException or JsonException)
        {
            _logger.LogWarning(ex, "Telebirr status query failed for {Reference}; reporting unknown.",
                providerReference);
            return new ProviderPaymentStatusDto
            {
                IsPaid = false,
                ProviderReference = providerReference,
                RawStatus = TelebirrStatusMap.Unknown
            };
        }
    }

    /// <summary>
    /// Checks the callback's "sign" over every other non-empty field (the signer's canonical form).
    /// Unverified when no Telebirr public key is configured; Rejected when the signature is missing or wrong.
    /// </summary>
    private CallbackAuthenticity VerifyCallback(JsonElement root)
    {
        if (!_signer.CanVerify)
        {
            return CallbackAuthenticity.Unverified;
        }

        var signature = root.TryGetProperty("sign", out var sign) && sign.ValueKind == JsonValueKind.String
            ? sign.GetString()
            : null;

        var fields = root.EnumerateObject()
            .Where(p => p.Name is not ("sign" or "sign_type"))
            .ToDictionary(
                p => p.Name,
                p => p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() ?? string.Empty : p.Value.GetRawText());

        try
        {
            return _signer.Verify(fields, signature) ? CallbackAuthenticity.Verified : CallbackAuthenticity.Rejected;
        }
        catch (Exception ex) when (ex is FormatException or System.Security.Cryptography.CryptographicException)
        {
            _logger.LogWarning(ex, "Telebirr callback signature could not be read; treating it as forged.");
            return CallbackAuthenticity.Rejected;
        }
    }

    /// <summary>Amounts arrive as a JSON number or a numeric string ("500.00"); anything else counts as unreported (0).</summary>
    private static long ToMinorUnits(JsonElement value)
    {
        decimal major;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out major) ||
            value.ValueKind == JsonValueKind.String &&
            decimal.TryParse(value.GetString(), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out major))
        {
            return (long)decimal.Round(major * 100, MidpointRounding.AwayFromZero);
        }
        return 0L;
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

            // Raw status is normalized through the seam; absent/unknown stays
            // UNKNOWN — it is NEVER treated as success (RAD §16, AT-002).
            var rawStatus = root.TryGetProperty("tradeStatus", out var status)
                ? status.GetString()
                : null;
            var tradeStatus = TelebirrStatusMap.Normalize(rawStatus);

            var outOrderNo = root.TryGetProperty("outOrderNo", out var order)
                ? order.GetString() ?? string.Empty
                : string.Empty;

            var tradeNo = root.TryGetProperty("tradeNo", out var trade)
                ? trade.GetString() ?? string.Empty
                : string.Empty;

            var amount = root.TryGetProperty("totalAmount", out var amt)
                ? ToMinorUnits(amt)
                : 0L;

            // Verify the callback signature with Telebirr's public key when one is configured.
            // Without a key the callback stays Unverified, and the payment service only applies
            // its outcome after Telebirr's status query confirms it.
            // TODO(PAY-03-T01): confirm the signed field set and decrypt encrypted callback
            // fields against the Telebirr sandbox once credentials are provisioned.
            return Task.FromResult(new ProviderEventDto
            {
                TradeStatus = tradeStatus,
                OutOrderNo = outOrderNo,
                ProviderReference = tradeNo,
                AmountMinorUnits = amount,
                RawPayload = rawBody,
                Authenticity = VerifyCallback(root)
            });
        }
        catch
        {
            return Task.FromResult(new ProviderEventDto
            {
                TradeStatus = TelebirrStatusMap.Unknown,
                RawPayload = rawBody
            });
        }
    }

    private Dictionary<string, string> BuildCreateParameters(CreatePaymentRequestDto request)
    {
        var formattedAmount = (request.AmountMinorUnits / 100.0m).ToString("F2");

        var parameters = new Dictionary<string, string>
        {
            ["appId"] = _options.AppId,
            ["outOrderNo"] = request.PaymentReference,
            ["totalAmount"] = formattedAmount,
            ["notifyUrl"] = request.NotifyUrl,
            ["returnUrl"] = request.ReturnUrl,
            ["receiveName"] = request.MerchantName,
            ["timestamp"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString(),
            ["nonce"] = Guid.NewGuid().ToString("N")
        };

        if (!string.IsNullOrWhiteSpace(_options.ShortCode))
            parameters["shortCode"] = _options.ShortCode;

        if (!string.IsNullOrWhiteSpace(request.CustomerPhone))
            parameters["payerPhone"] = request.CustomerPhone;

        return parameters;
    }

    private static CreatePaymentResultDto BuildLocalSimulatedResult(CreatePaymentRequestDto req)
    {
        var tradeNo = $"TB-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}"[..24];

        // The simulated flow always lands on the hosted checkout app (absolute URL on
        // AllTech_CHECKOUT_URL), never on the backend and never straight to the merchant's
        // return URL, so the customer goes through the checkout page.
        var checkoutBaseUrl = (Environment.GetEnvironmentVariable("AllTech_CHECKOUT_URL") ?? "http://localhost:7074")
            .TrimEnd('/');
        var checkoutUrl = $"{checkoutBaseUrl}/checkout/simulated/telebirr?tradeNo={Uri.EscapeDataString(tradeNo)}";
        if (!string.IsNullOrWhiteSpace(req.ReturnUrl))
            checkoutUrl += $"&returnUrl={Uri.EscapeDataString(req.ReturnUrl)}";

        return new CreatePaymentResultDto
        {
            Success = true,
            RedirectUrl = checkoutUrl,
            ProviderReference = tradeNo
        };
    }

    private bool IsSandbox => _environmentContext?.IsSandbox == true;

    private sealed class TelebirrResponse
    {
        public int Code { get; set; }
        public TelebirrData? Data { get; set; }
    }

    private sealed class TelebirrData
    {
        public string? ToPayUrl { get; set; }
        public string? TradeNo { get; set; }
    }

    private sealed class TelebirrStatusResponse
    {
        public string? TradeStatus { get; set; }
        public decimal? PaidAmount { get; set; }
    }
}
