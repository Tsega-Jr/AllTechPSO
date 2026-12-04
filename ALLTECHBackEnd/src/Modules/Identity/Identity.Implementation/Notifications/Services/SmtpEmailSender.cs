using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using AllTech.Identity.Implementation.Notifications.Interfaces;

namespace AllTech.Identity.Implementation.Notifications.Services;

/// <summary>
/// Production-grade email delivery service supporting SMTP with automatic
/// development / simulated console fallback.
/// </summary>
public sealed class SmtpEmailSender : IEmailSender
{
    private readonly IConfiguration _configuration;
    private readonly ILogger<SmtpEmailSender> _logger;
    private readonly IHostEnvironment _environment;

    public SmtpEmailSender(
        IConfiguration configuration,
        ILogger<SmtpEmailSender> logger,
        IHostEnvironment environment)
    {
        _configuration = configuration;
        _logger = logger;
        _environment = environment;
    }

    public async Task SendAsync(string to, string subject, string htmlBody, CancellationToken ct = default)
    {
        var smtpHost = _configuration["SMTP:Host"] ?? _configuration["SMTP_HOST"];
        var pass = _configuration["SMTP:Password"] ?? _configuration["SMTP_PASS"];

        if (string.IsNullOrWhiteSpace(smtpHost) || (smtpHost.Contains("gmail", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(pass)))
        {
            // Development / Local simulated fallback: output to console so developers can verify & test links locally.
            // Never log sensitive tokens or secrets to structured application logger.
            _logger.LogInformation("Password reset notification dispatched for recipient {Email} (simulated local delivery; configure SMTP:Password to send live)", to);

            Console.WriteLine();
            Console.WriteLine("================================================================================");
            Console.WriteLine("[AllTech Email Notification - Local / Development Delivery]");
            if (string.IsNullOrWhiteSpace(pass) && !string.IsNullOrWhiteSpace(smtpHost))
            {
                Console.WriteLine("NOTE: Gmail SMTP is configured but SMTP:Password (App Password) is empty.");
                Console.WriteLine("To send real emails, set your 16-character Google App Password in appsettings.json.");
            }
            Console.WriteLine($"To: {to}");
            Console.WriteLine($"Subject: {subject}");
            Console.WriteLine("--------------------------------------------------------------------------------");
            Console.WriteLine(htmlBody);
            Console.WriteLine("================================================================================");
            Console.WriteLine();
            return;
        }

        var portStr = _configuration["SMTP:Port"] ?? _configuration["SMTP_PORT"];
        var port = int.TryParse(portStr, out var p) ? p : 587;
        var user = _configuration["SMTP:Username"] ?? _configuration["SMTP_USER"];
        var fromAddress = _configuration["SMTP:FromAddress"] ?? _configuration["SMTP_FROM_ADDRESS"] ?? "noreply@alltech.et";
        var fromName = _configuration["SMTP:FromName"] ?? _configuration["SMTP_FROM_NAME"] ?? "ALL-Tech Payment";
        var sslStr = _configuration["SMTP:EnableSsl"] ?? _configuration["SMTP_ENABLE_SSL"];
        var enableSsl = bool.TryParse(sslStr, out var ssl) ? ssl : (port == 587 || port == 465);

        try
        {
            var cleanPass = pass?.Replace(" ", "").Trim() ?? string.Empty;
            using var client = new SmtpClient(smtpHost, port)
            {
                Port = port,
                EnableSsl = enableSsl,
                UseDefaultCredentials = false,
                Credentials = !string.IsNullOrWhiteSpace(user) ? new NetworkCredential(user.Trim(), cleanPass) : null,
                DeliveryMethod = SmtpDeliveryMethod.Network,
                Timeout = 15000
            };

            using var message = new MailMessage
            {
                From = new MailAddress(fromAddress, fromName),
                Subject = subject,
                Body = htmlBody,
                IsBodyHtml = true
            };
            message.To.Add(to);

            await client.SendMailAsync(message, ct);
            _logger.LogInformation("Email successfully sent to {Email} with subject '{Subject}'", to, subject);
        }
        catch (Exception ex)
        {
            // Never leak passwords, password hashes, or reset tokens into application logs
            _logger.LogError(ex, "Failed to send email via SMTP to {Email}. Subject: {Subject}", to, subject);
            
            if (_environment.IsDevelopment())
            {
                Console.WriteLine();
                Console.WriteLine($"[AllTech Email SMTP Exception: {ex.Message}. Falling back to console preview for development]");
                Console.WriteLine($"To: {to}");
                Console.WriteLine($"Subject: {subject}");
                Console.WriteLine(htmlBody);
                Console.WriteLine();
            }
            else
            {
                throw;
            }
        }
    }
}
