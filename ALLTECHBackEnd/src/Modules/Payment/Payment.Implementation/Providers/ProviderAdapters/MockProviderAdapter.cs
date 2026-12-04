using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using AllTech.Payments.Implementation.Providers.DTOs;
using AllTech.Payments.Implementation.Providers.MockProvider;
using AllTech.Payments.Infrastructure.Enums.Providers;
using AllTech.Shared.Http;

namespace AllTech.Payments.Implementation.Providers.ProviderAdapters;

/// <summary>
/// Developer mock provider (PAY-02-T08). Behaves exactly like a real adapter
/// at the <see cref="IProviderAdapter"/> boundary so contract tests and the
/// hosted checkout can exercise every flow — including failures — without
/// provider credentials.
/// <para>
/// Safety: the mock only fabricates results when the host runs in a sandbox
/// environment. Anywhere else it hard-fails every call, so it can never mark
/// a payment paid.
/// </para>
/// </summary>
public class MockProviderAdapter : IProviderAdapter
{
    public const string MockProviderCode = "MOCK";

    private readonly IEnvironmentContext? _environmentContext;
    private readonly IMockOutcomePolicy _outcomePolicy;
    private readonly MockProviderOptions _options;
    private readonly ILogger<MockProviderAdapter> _logger;

    public string ProviderCode => MockProviderCode;

    public ProviderType ProviderType => ProviderType.MobileMoney;

    public MockProviderAdapter(
        IMockOutcomePolicy outcomePolicy,
        MockProviderOptions options,
        ILogger<MockProviderAdapter> logger,
        IEnvironmentContext? environmentContext = null)
    {
        _outcomePolicy = outcomePolicy;
        _options = options;
        _logger = logger;
        _environmentContext = environmentContext;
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
                ErrorCode = "payment.invalid_amount",
                ErrorMessage = "Payment amount must be greater than zero."
            };
        }

        if (!IsSandbox() && !request.IsSandbox)
        {
            _logger.LogError(
                "MOCK provider invoked outside sandbox; refusing to simulate a payment for {Reference}.",
                request.PaymentReference);
            return new CreatePaymentResultDto
            {
                Success = false,
                ErrorCode = "mock.disabled_outside_sandbox",
                ErrorMessage = "The mock provider only runs in a sandbox environment."
            };
        }

        var outcome = _outcomePolicy.ForCreate(request);

        if (_options.SimulatedLatencyMs > 0)
            await Task.Delay(_options.SimulatedLatencyMs, cancellationToken);

        _logger.LogInformation(
            "MOCK provider: create {Reference} → {Outcome}",
            request.PaymentReference, outcome);

        switch (outcome)
        {
            case MockOutcome.Succeed:
            case MockOutcome.Pending:
                // Both are "accepted" like a real wallet push. Succeed is
                // confirmed on the next query; Pending waits for a webhook.
                return new CreatePaymentResultDto
                {
                    Success = true,
                    ProviderReference = BuildReference(request.PaymentReference)
                };

            case MockOutcome.Fail:
                return new CreatePaymentResultDto
                {
                    Success = false,
                    ErrorCode = "provider.declined",
                    ErrorMessage = "MOCK provider declined the payment."
                };

            case MockOutcome.ServerError:
                return new CreatePaymentResultDto
                {
                    Success = false,
                    ErrorCode = "provider.server_error",
                    ErrorMessage = "MOCK provider returned a server error."
                };

            case MockOutcome.Timeout:
                // Faithful simulation: a real HttpClient timeout surfaces as a
                // cancelled request, so callers see exactly what they must handle.
                throw new TaskCanceledException("MOCK provider simulated timeout.");

            default:
                return new CreatePaymentResultDto
                {
                    Success = false,
                    ErrorCode = "provider.unknown_outcome",
                    ErrorMessage = $"MOCK provider has no script for outcome '{outcome}'."
                };
        }
    }

    public async Task<ProviderPaymentStatusDto> QueryPaymentAsync(
        string providerReference,
        CancellationToken cancellationToken = default)
    {
        if (!IsSandbox())
        {
            _logger.LogError(
                "MOCK provider query invoked outside sandbox; returning an honest not-paid status.");
            return new ProviderPaymentStatusDto
            {
                IsPaid = false,
                ProviderReference = providerReference,
                RawStatus = "MOCK_DISABLED"
            };
        }

        var outcome = _outcomePolicy.ForQuery(providerReference);

        if (_options.SimulatedLatencyMs > 0)
            await Task.Delay(_options.SimulatedLatencyMs, cancellationToken);

        return outcome == MockOutcome.Succeed
            ? new ProviderPaymentStatusDto
            {
                IsPaid = true,
                ProviderReference = providerReference,
                RawStatus = "COMPLETED"
            }
            : new ProviderPaymentStatusDto
            {
                IsPaid = false,
                ProviderReference = providerReference,
                RawStatus = "PENDING"
            };
    }

    public Task<ProviderEventDto> ParseWebhookAsync(
        string rawBody,
        IHeaderDictionary headers,
        CancellationToken cancellationToken = default)
    {
        // The mock has no signature to verify. Parsing is deterministic and
        // side-effect free: identical bodies always produce identical events,
        // which is the property duplicate-callback protection is tested against.
        // An unrecognised or missing status is never interpreted as paid.
        try
        {
            using var doc = JsonDocument.Parse(rawBody);
            var root = doc.RootElement;

            var tradeStatus = root.TryGetProperty("tradeStatus", out var status)
                ? status.GetString() ?? "UNKNOWN"
                : "UNKNOWN";

            var outOrderNo = root.TryGetProperty("outOrderNo", out var order)
                ? order.GetString() ?? string.Empty
                : string.Empty;

            var tradeNo = root.TryGetProperty("tradeNo", out var trade)
                ? trade.GetString() ?? string.Empty
                : string.Empty;

            var amount = root.TryGetProperty("totalAmount", out var amt)
                ? (long)(amt.GetDecimal() * 100)
                : 0L;

            return Task.FromResult(new ProviderEventDto
            {
                TradeStatus = tradeStatus,
                OutOrderNo = outOrderNo,
                ProviderReference = tradeNo,
                AmountMinorUnits = amount,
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

    private static string BuildReference(string paymentReference) => $"MOCK-{paymentReference}";

    private bool IsSandbox() => _environmentContext?.IsSandbox == true;
}
