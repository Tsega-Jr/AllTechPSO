using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Payments.Infrastructure.Models;
using AllTech.Shared.Http;
using AllTech.Shared.Security;

namespace AllTech.Payments.Implementation.Services;

/// <summary>
/// CHK-01-T04 signed merchant return URLs.
/// Scheme (KI-13 decision): query params <c>paymentId, status, ts, sig</c> where
/// <c>sig = HMAC-SHA256("{paymentId}.{status}.{ts}", merchantSigningSecret)</c>
/// as lowercase hex, ts = Unix seconds UTC. Merchants verify by recomputing the
/// HMAC and rejecting timestamps outside a ±5 minute window (replay protection).
/// The signing secret resolves exactly like outbound webhook signing
/// (OutboxService.ResolveSigningSecret): merchant-provided intent metadata
/// "WebhookSecret" wins, otherwise the deterministic per-environment secret.
/// </summary>
public class ReturnSignatureService : IReturnSignatureService
{
    public const int DefaultToleranceSeconds = 300;

    /// <inheritdoc/>
    public string ComputeSignature(Guid intentId, string status, long timestampUnixSeconds, string signingSecret)
    {
        var canonical = $"{intentId.ToString("D")}.{status}.{timestampUnixSeconds}";
        var hash = HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(signingSecret),
            Encoding.UTF8.GetBytes(canonical));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    /// <inheritdoc/>
    public string? BuildSignedReturnUrl(
        Guid intentId,
        string status,
        string? returnUrl,
        string signingSecret,
        long? timestampUnixSeconds = null)
    {
        if (string.IsNullOrWhiteSpace(returnUrl))
            return null;

        // Never sign or redirect to non-http(s) targets (javascript:, data:, relative, etc.).
        if (!Uri.TryCreate(returnUrl.Trim(), UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
            return null;

        var ts = timestampUnixSeconds ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var sig = ComputeSignature(intentId, status, ts, signingSecret);

        var builder = new UriBuilder(uri);
        var signedParams =
            $"paymentId={Uri.EscapeDataString(intentId.ToString("D"))}" +
            $"&status={Uri.EscapeDataString(status)}" +
            $"&ts={ts}" +
            $"&sig={sig}";
        builder.Query = string.IsNullOrEmpty(builder.Query)
            ? signedParams
            : $"{builder.Query}&{signedParams}";

        return builder.Uri.ToString();
    }

    /// <inheritdoc/>
    public bool IsTimestampValid(long timestampUnixSeconds, int toleranceSeconds = DefaultToleranceSeconds)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        return Math.Abs(now - timestampUnixSeconds) <= toleranceSeconds;
    }

    /// <summary>
    /// Resolves the merchant signing secret for one payment intent — same
    /// precedence as OutboxService.ResolveSigningSecret: intent metadata
    /// "WebhookSecret"/"webhook_secret" first, then the deterministic
    /// per-environment secret. Public static so the decoration layer and tests
    /// share one resolution path.
    /// </summary>
    public static string ResolveSigningSecret(PaymentIntent intent, IEnvironmentContext environment)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(intent.Metadata))
            {
                using var doc = JsonDocument.Parse(intent.Metadata);
                foreach (var key in new[] { "WebhookSecret", "webhook_secret" })
                {
                    if (doc.RootElement.TryGetProperty(key, out var value) &&
                        !string.IsNullOrWhiteSpace(value.GetString()))
                    {
                        return value.GetString()!.Trim();
                    }
                }
            }
        }
        catch (JsonException)
        {
            // Malformed metadata falls through to the environment secret.
        }

        return WebhookSecurity.GenerateSigningSecret(environment.IsSandbox);
    }
}
