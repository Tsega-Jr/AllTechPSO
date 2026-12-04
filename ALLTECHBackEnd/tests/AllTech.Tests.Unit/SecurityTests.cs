using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using AllTech.Identity.Implementation.Services;
using AllTech.Shared.Exceptions;
using AllTech.Shared.Middlewares;
using AllTech.Shared.Options;
using AllTech.Shared.Security;
using Xunit;

namespace AllTech.Tests.Unit;

public class SecurityHeadersTests
{
    private static async Task<(string Name, string Value)[]> InvokeAndCollectHeaders()
    {
        var context = new DefaultHttpContext();
        await new SecurityHeadersMiddleware(_ => Task.CompletedTask).InvokeAsync(context);
        return context.Response.Headers
            .Select(kv => (kv.Key, kv.Value.ToString()))
            .ToArray();
    }

    [Fact]
    public async Task EmitsStandardHeaderNames()
    {
        var headers = await InvokeAndCollectHeaders();

        Assert.Equal("nosniff", headers.First(h => h.Name == "X-Content-Type-Options").Value);
        Assert.Equal("DENY", headers.First(h => h.Name == "X-Frame-Options").Value);
        Assert.Equal("none", headers.First(h => h.Name == "X-Permitted-Cross-Domain-Policies").Value);
    }

    [Fact]
    public async Task EmitsContentSecurityPolicyAndCrossOriginPolicies()
    {
        var headers = await InvokeAndCollectHeaders();

        Assert.Contains(headers, h => h.Name == "Content-Security-Policy" && h.Value.Contains("default-src 'none'"));
        Assert.Contains(headers, h => h.Name == "Content-Security-Policy" && h.Value.Contains("frame-ancestors 'none'"));
        Assert.Equal("same-origin", headers.First(h => h.Name == "Cross-Origin-Resource-Policy").Value);
        Assert.Equal("same-origin", headers.First(h => h.Name == "Cross-Origin-Opener-Policy").Value);
    }

    [Fact]
    public async Task DoesNotEmitDeprecatedPForgedHeaderNames()
    {
        var headers = await InvokeAndCollectHeaders();

        Assert.DoesNotContain(headers, h => h.Name == "P-Content-Type-Options");
        Assert.DoesNotContain(headers, h => h.Name == "P-Frame-Options");
        Assert.DoesNotContain(headers, h => h.Name == "P-Permitted-Cross-Domain-Policies");
    }
}

public class PhoneRulesTests
{
    [Theory]
    [InlineData("+251 911 00 00 00", "251911000000")]
    [InlineData("251911000000", "251911000000")]
    [InlineData("(251) 911-0000-00", "251911000000")]
    [InlineData("911000000", "911000000")]
    [InlineData("+251913040250", "251913040250")]
    [InlineData("0913040250", "251913040250")]
    [InlineData("0911 00 00 01", "251911000001")]
    public void Normalize_StripsFormatting_ConvertsNationalToInternational(string input, string expected)
    {
        Assert.Equal(expected, PhoneRules.Normalize(input));
    }

    [Theory]
    [InlineData("+251913040250", true)]
    [InlineData("0913040250", true)]
    [InlineData("9110000", true)]
    [InlineData("123", false)]
    [InlineData("", false)]
    [InlineData("+2519110000001234567", false)]
    [InlineData("abc", false)]
    public void IsValid_EnforcesDigitCount(string input, bool expected)
    {
        Assert.Equal(expected, PhoneRules.IsValid(input));
    }

    [Fact]
    public void Normalize_InternationalAndNationalSpellingsMatch()
    {
        Assert.Equal(
            PhoneRules.Normalize("+251913040250"),
            PhoneRules.Normalize("0913040250"));
    }

    [Fact]
    public void RequireValid_ThrowsOnInvalid()
    {
        Assert.Throws<DomainException>(() => PhoneRules.RequireValid("nope"));
    }
}

public class LoginThrottleTests
{
    private static LoginThrottleService Create() => new(new SecurityOptions { MaxLoginAttempts = 5, LockoutMinutes = 1 });

    [Fact]
    public void Check_AllowsAttemptsBelowThreshold()
    {
        var throttle = Create();

        for (var i = 0; i < 4; i++)
        {
            throttle.RecordFailure("admin@alltech.et", "10.0.0.1");
        }

        throttle.Check("admin@alltech.et", "10.0.0.1");
    }

    [Fact]
    public void Check_BlocksAfterThreshold()
    {
        var throttle = Create();

        for (var i = 0; i < 5; i++)
        {
            throttle.RecordFailure("admin@alltech.et", "10.0.0.1");
        }

        Assert.Throws<DomainException>(() => throttle.Check("admin@alltech.et", "10.0.0.1"));
    }

    [Fact]
    public void Check_IgnoresCaseOfEmail()
    {
        var throttle = Create();

        for (var i = 0; i < 5; i++)
        {
            throttle.RecordFailure("ADMIN@alltech.et", "10.0.0.1");
        }

        Assert.Throws<DomainException>(() => throttle.Check("admin@alltech.et", "10.0.0.2"));
    }

    [Fact]
    public void RecordFailure_DoesNotBlockOtherEmails()
    {
        var throttle = Create();

        for (var i = 0; i < 5; i++)
        {
            throttle.RecordFailure("admin@alltech.et", "10.0.0.1");
        }

        throttle.Check("other@alltech.et", "10.0.0.2");
    }

    [Fact]
    public void Reset_ClearsBlockedEmail()
    {
        var throttle = Create();

        for (var i = 0; i < 5; i++)
        {
            throttle.RecordFailure("admin@alltech.et", "10.0.0.1");
        }

        throttle.Reset("admin@alltech.et");
        throttle.Check("admin@alltech.et", "10.0.0.2");
    }
}

public class ContentGuardTests
{
    [Fact]
    public void SanitizeHtml_RemovesScriptBlocks()
    {
        var result = ContentGuard.SanitizeHtml("<script>alert('x')</script>hello");

        Assert.Equal("hello", result);
    }

    [Fact]
    public void SanitizeHtml_StripsEventHandlers()
    {
        var result = ContentGuard.SanitizeHtml("<p onclick=\"alert(1)\">hi</p>");

        Assert.Equal("<p>hi</p>", result);
    }

    [Fact]
    public void SanitizeHtml_RemovesJavascriptHref()
    {
        var result = ContentGuard.SanitizeHtml("<a href=\"javascript:alert(1)\">x</a>");

        Assert.Equal("<a>x</a>", result);
    }

    [Fact]
    public void SanitizeHtml_RemovesIframesAndKeepsText()
    {
        var result = ContentGuard.SanitizeHtml("<iframe src=\"https://evil.example\"></iframe>keep");

        Assert.Equal("keep", result);
    }

    [Fact]
    public void SanitizeHtml_AllowsSafeTagsAndStripsUnsafeTable()
    {
        var result = ContentGuard.SanitizeHtml("<b>bold</b><table><tr><td>cell</td></tr></table>");

        Assert.Equal("<b>bold</b>cell", result);
    }

    [Theory]
    [InlineData("https://example.com/path", true)]
    [InlineData("http://example.com", true)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("data:text/html,<b>x</b>", false)]
    [InlineData("ftp://example.com", false)]
    [InlineData("https://user:pass@example.com", false)]
    public void IsSafeHttpUrl_ValidatesSchemes(string input, bool expected)
    {
        Assert.Equal(expected, ContentGuard.IsSafeHttpUrl(input, out _));
    }

    [Fact]
    public void ResolveSafeRedirect_AllowsSameHostAndRelative()
    {
        Assert.Equal("/users", ContentGuard.ResolveSafeRedirect("/users", "https://AllTech.et"));
        Assert.Equal(
            "https://AllTech.et/account",
            ContentGuard.ResolveSafeRedirect("https://AllTech.et/account", "https://AllTech.et"));
    }

    [Fact]
    public void ResolveSafeRedirect_RejectsOpenRedirects()
    {
        Assert.Null(ContentGuard.ResolveSafeRedirect("//evil.example", "https://AllTech.et"));
        Assert.Null(ContentGuard.ResolveSafeRedirect("https://evil.example/steal", "https://AllTech.et"));
        Assert.Null(ContentGuard.ResolveSafeRedirect("javascript:alert(1)", "https://AllTech.et"));
    }

    [Fact]
    public void NormalizeText_CollapsesWhitespaceAndStripsControlChars()
    {
        Assert.Equal("Hello World", ContentGuard.NormalizeText("  Hello\t  World\n", 50));
        Assert.Equal("AB", ContentGuard.NormalizeText("A\u0000B", 50));
    }
}

public class CryptoSecurityTests
{
    [Fact]
    public void ApiKeySecurity_HashKey_Should_Be_Deterministic()
    {
        var key = "sk_test_abcdef1234567890";
        var hash1 = ApiKeySecurity.HashKey(key);
        var hash2 = ApiKeySecurity.HashKey(key);

        Assert.Equal(hash1, hash2);
        Assert.Equal(64, hash1.Length); // SHA-256 hex length
    }

    [Fact]
    public void WebhookSecurity_Signature_Verification_Should_Prevent_Tampering_And_Replay()
    {
        var secret = WebhookSecurity.GenerateSigningSecret(isSandbox: true);
        var payload = "{\"event\":\"payment.succeeded\",\"amount\":5000}";
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        var signature = WebhookSecurity.ComputeSignature(payload, secret, now);
        var header = WebhookSecurity.FormatSignatureHeader(now, signature);

        // 1. Valid signature passes
        Assert.True(WebhookSecurity.VerifySignature(payload, header, secret));

        // 2. Wrong secret fails
        var otherSecret = WebhookSecurity.GenerateSigningSecret(isSandbox: false);
        Assert.False(WebhookSecurity.VerifySignature(payload, header, otherSecret));

        // 3. Tampered payload fails
        var tamperedPayload = "{\"event\":\"payment.succeeded\",\"amount\":999999}";
        Assert.False(WebhookSecurity.VerifySignature(tamperedPayload, header, secret));

        // 4. Replay attack with expired timestamp fails (e.g. 10 minutes old)
        var oldTime = DateTimeOffset.UtcNow.AddMinutes(-10).ToUnixTimeSeconds();
        var oldSignature = WebhookSecurity.ComputeSignature(payload, secret, oldTime);
        var oldHeader = WebhookSecurity.FormatSignatureHeader(oldTime, oldSignature);
        Assert.False(WebhookSecurity.VerifySignature(payload, oldHeader, secret, TimeSpan.FromMinutes(5)));
    }
}