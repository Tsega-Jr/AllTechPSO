using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Services;
using AllTech.Payments.Infrastructure.Models;
using AllTech.Shared.Enums;
using AllTech.Shared.Http;
using Xunit;

namespace AllTech.Tests.Unit;

/// <summary>
/// Unit tests for the signed merchant return URL scheme (CHK-01-T04, KI-13):
/// deterministic HMAC, tamper detection, safe URL handling, replay window,
/// secret resolution precedence.
/// </summary>
public class ReturnSignatureTests
{
    private static readonly string Secret = "whsec_test_merchant_secret";

    private static readonly ReturnSignatureService Service = new();

    private static readonly Guid IntentId = Guid.Parse("01937034-1234-5678-9abc-def012345678");

    private static IEnvironmentContext Env(bool sandbox = true) =>
        new TestEnvironmentContext { IsSandbox = sandbox };

    // ── Signature ────────────────────────────────────────────────────────

    [Fact]
    public void ComputeSignature_Is_Deterministic_64CharLowercaseHex()
    {
        var s1 = Service.ComputeSignature(IntentId, "succeeded", 1_700_000_000, Secret);
        var s2 = Service.ComputeSignature(IntentId, "succeeded", 1_700_000_000, Secret);

        Assert.Equal(s1, s2);
        Assert.Equal(64, s1.Length);
        Assert.True(s1.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f')),
            "signature must be lowercase hex");
    }

    [Fact]
    public void ComputeSignature_Changes_When_Any_Signed_Field_Changes()
    {
        var baseline = Service.ComputeSignature(IntentId, "succeeded", 1_700_000_000, Secret);

        Assert.NotEqual(baseline, Service.ComputeSignature(IntentId, "failed", 1_700_000_000, Secret));
        Assert.NotEqual(baseline, Service.ComputeSignature(IntentId, "succeeded", 1_700_000_001, Secret));
        Assert.NotEqual(baseline, Service.ComputeSignature(Guid.NewGuid(), "succeeded", 1_700_000_000, Secret));
        Assert.NotEqual(baseline, Service.ComputeSignature(IntentId, "succeeded", 1_700_000_000, Secret + "x"));
    }

    // ── Signed URL building ──────────────────────────────────────────────

    [Fact]
    public void BuildSignedReturnUrl_Appends_All_Four_Params()
    {
        var url = Service.BuildSignedReturnUrl(
            IntentId, "succeeded", "https://shop.example.et/thank-you", Secret,
            timestampUnixSeconds: 1_700_000_000);

        Assert.NotNull(url);
        Assert.Contains("paymentId=" + IntentId.ToString("D"), url);
        Assert.Contains("status=succeeded", url);
        Assert.Contains("ts=1700000000", url);
        var sig = Service.ComputeSignature(IntentId, "succeeded", 1_700_000_000, Secret);
        Assert.Contains("sig=" + sig, url);
    }

    [Fact]
    public void BuildSignedReturnUrl_Preserves_Existing_Query()
    {
        var url = Service.BuildSignedReturnUrl(
            IntentId, "succeeded", "https://shop.example.et/thank-you?order=123", Secret,
            timestampUnixSeconds: 1_700_000_000);

        Assert.NotNull(url);
        Assert.Contains("order=123", url);
        Assert.Contains("sig=", url);
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/html,<h1>x")]
    [InlineData("/relative/path")]
    [InlineData("ftp://shop.example.et/callback")]
    [InlineData("")]
    public void BuildSignedReturnUrl_Refuses_Non_HttpsTargets(string unsafeUrl)
    {
        var url = Service.BuildSignedReturnUrl(IntentId, "succeeded", unsafeUrl, Secret);
        Assert.Null(url);
    }

    [Fact]
    public void BuildSignedReturnUrl_Returns_Null_For_Null_ReturnUrl()
    {
        Assert.Null(Service.BuildSignedReturnUrl(IntentId, "succeeded", null, Secret));
    }

    // ── Replay window ────────────────────────────────────────────────────

    [Fact]
    public void IsTimestampValid_Accepts_Now_And_Rejects_Stale()
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        Assert.True(Service.IsTimestampValid(now));
        Assert.True(Service.IsTimestampValid(now - 299));
        Assert.False(Service.IsTimestampValid(now - 301));
        Assert.False(Service.IsTimestampValid(now + 301));
    }

    // ── Secret resolution ────────────────────────────────────────────────

    [Fact]
    public void ResolveSigningSecret_Metadata_Secret_Wins()
    {
        var intent = new PaymentIntent
        {
            Metadata = JsonSerializer.Serialize(new { WebhookSecret = "whsec_from_metadata" })
        };

        Assert.Equal("whsec_from_metadata", ReturnSignatureService.ResolveSigningSecret(intent, Env()));
    }

    [Fact]
    public void ResolveSigningSecret_Falls_Back_When_Metadata_Malformed_Or_Missing()
    {
        var malformed = new PaymentIntent { Metadata = "{not valid json" };
        var missing = new PaymentIntent { Metadata = "{}" };

        Assert.False(string.IsNullOrWhiteSpace(
            ReturnSignatureService.ResolveSigningSecret(malformed, Env())));
        Assert.False(string.IsNullOrWhiteSpace(
            ReturnSignatureService.ResolveSigningSecret(missing, Env())));
    }

    // ── Terminal-status gate ─────────────────────────────────────────────

    [Fact]
    public void TerminalStatuses_Cover_All_Final_Outcomes()
    {
        // Sanity: every status the pages care about is treated as terminal.
        var terminal = new[] { "succeeded", "failed", "expired", "refunded", "partially_refunded", "cancelled", "canceled" };
        foreach (var s in terminal)
            Assert.True(PaymentIntentService.TerminalStatusesForReturn.Contains(s),
                $"'{s}' must be terminal");
    }
}
