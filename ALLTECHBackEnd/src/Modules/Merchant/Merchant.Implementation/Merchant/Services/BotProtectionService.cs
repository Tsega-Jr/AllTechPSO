using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using AllTech.Merchants.Implementation.Interfaces;
using AllTech.Shared.Exceptions;

namespace AllTech.Merchants.Implementation.Services;

public class BotProtectionOptions
{
    public bool Enabled { get; set; } = true;
    public string Provider { get; set; } = "Turnstile"; // "Turnstile" or "ReCaptcha"
    // Cloudflare Turnstile official test sitekey (always passes)
    public string SiteKey { get; set; } = "1x00000000000000000000AA";
    // Cloudflare Turnstile official test secret key
    public string SecretKey { get; set; } = "1x0000000000000000000000000000000AA";
}

public class BotProtectionService : IBotProtectionService
{
    private readonly HttpClient _httpClient;
    private readonly BotProtectionOptions _options;
    private readonly IHostEnvironment _environment;
    private readonly ILogger<BotProtectionService> _logger;

    public BotProtectionService(
        HttpClient httpClient,
        IConfiguration configuration,
        IHostEnvironment environment,
        ILogger<BotProtectionService> logger)
    {
        _httpClient = httpClient;
        _environment = environment;
        _logger = logger;

        _options = configuration.GetSection("BotProtection").Get<BotProtectionOptions>() ?? new BotProtectionOptions();
    }

    public BotProtectionConfigDto GetConfig()
    {
        return new BotProtectionConfigDto(
            _options.Enabled,
            _options.Provider,
            _options.SiteKey);
    }

    public async Task ValidateTokenAsync(string? token, string? remoteIp, CancellationToken ct = default)
    {
        if (!_options.Enabled)
        {
            return;
        }

        // Allow demo/test bypass token in development
        if (_environment.IsDevelopment() && token == "demo-turnstile-bypass-token")
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(token))
        {
            throw new DomainException(400, "bot_protection.token_required", "Bot security verification is required. Please complete the verification challenge.");
        }

        try
        {
            if (_options.Provider.Equals("ReCaptcha", StringComparison.OrdinalIgnoreCase))
            {
                await ValidateReCaptchaAsync(token, remoteIp, ct);
            }
            else
            {
                await ValidateTurnstileAsync(token, remoteIp, ct);
            }
        }
        catch (DomainException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error validating bot protection token.");
            if (_environment.IsDevelopment())
            {
                _logger.LogWarning("Bypassing bot protection verification in development due to connection error.");
                return;
            }
            throw new DomainException(500, "bot_protection.error", "Unable to verify security challenge at this time. Please try again.");
        }
    }

    private async Task ValidateTurnstileAsync(string token, string? remoteIp, CancellationToken ct)
    {
        var parameters = new Dictionary<string, string>
        {
            { "secret", _options.SecretKey },
            { "response", token }
        };

        if (!string.IsNullOrWhiteSpace(remoteIp))
        {
            parameters.Add("remoteip", remoteIp);
        }

        using var content = new FormUrlEncodedContent(parameters);
        var response = await _httpClient.PostAsync("https://challenges.cloudflare.com/turnstile/v0/siteverify", content, ct);

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning("Turnstile API returned non-success status code: {StatusCode}", response.StatusCode);
            throw new DomainException(400, "bot_protection.failed", "Bot security verification failed. Please try again.");
        }

        var result = await response.Content.ReadFromJsonAsync<TurnstileVerificationResponse>(cancellationToken: ct);
        if (result == null || !result.Success)
        {
            _logger.LogWarning("Turnstile verification failed. Error codes: {ErrorCodes}", string.Join(", ", result?.ErrorCodes ?? []));
            throw new DomainException(400, "bot_protection.failed", "Bot security verification failed. Please refresh the security challenge.");
        }
    }

    private async Task ValidateReCaptchaAsync(string token, string? remoteIp, CancellationToken ct)
    {
        var parameters = new Dictionary<string, string>
        {
            { "secret", _options.SecretKey },
            { "response", token }
        };

        if (!string.IsNullOrWhiteSpace(remoteIp))
        {
            parameters.Add("remoteip", remoteIp);
        }

        using var content = new FormUrlEncodedContent(parameters);
        var response = await _httpClient.PostAsync("https://www.google.com/recaptcha/api/siteverify", content, ct);

        if (!response.IsSuccessStatusCode)
        {
            throw new DomainException(400, "bot_protection.failed", "reCAPTCHA verification failed.");
        }

        var result = await response.Content.ReadFromJsonAsync<ReCaptchaVerificationResponse>(cancellationToken: ct);
        if (result == null || !result.Success || (result.Score.HasValue && result.Score.Value < 0.5f))
        {
            _logger.LogWarning("reCAPTCHA score too low or verification failed. Score: {Score}", result?.Score);
            throw new DomainException(400, "bot_protection.failed", "Bot security verification failed.");
        }
    }

    private record TurnstileVerificationResponse(
        [property: JsonPropertyName("success")] bool Success,
        [property: JsonPropertyName("error-codes")] string[]? ErrorCodes,
        [property: JsonPropertyName("challenge_ts")] string? ChallengeTs,
        [property: JsonPropertyName("hostname")] string? Hostname);

    private record ReCaptchaVerificationResponse(
        [property: JsonPropertyName("success")] bool Success,
        [property: JsonPropertyName("score")] float? Score,
        [property: JsonPropertyName("action")] string? Action,
        [property: JsonPropertyName("error-codes")] string[]? ErrorCodes);
}
