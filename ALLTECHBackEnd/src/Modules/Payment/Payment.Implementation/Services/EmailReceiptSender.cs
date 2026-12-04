using System;
using System.Net;
using System.Net.Mail;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using AllTech.Payments.Implementation.Interfaces;

namespace AllTech.Payments.Implementation.Services;

public class EmailReceiptSender : IEmailReceiptSender
{
    private readonly IConfiguration _configuration;
    private readonly ILogger<EmailReceiptSender> _logger;

    public EmailReceiptSender(IConfiguration configuration, ILogger<EmailReceiptSender> logger)
    {
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<EmailSendResult> SendReceiptAsync(EmailReceiptRequest request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.ToEmail))
            return new EmailSendResult(false, null, "Recipient email is required.");

        var smtpHost = _configuration["SMTP:Host"] ?? _configuration["SMTP_HOST"];
        var htmlBody = GenerateReceiptHtml(request);

        if (string.IsNullOrWhiteSpace(smtpHost))
        {
            _logger.LogInformation("[EMAIL-SIMULATED] To: {Email} | Subject: Payment Receipt - {OrderRef} | Amount: {Amount} {Currency}",
                request.ToEmail, request.OrderReference, (request.AmountMinorUnits / 100.0).ToString("N2"), request.Currency);
            return new EmailSendResult(true, $"sim_email_{Guid.NewGuid():N}", null);
        }

        return await SendSmtpEmailAsync(smtpHost, request.ToEmail, request.OrderReference, htmlBody);
    }

    private async Task<EmailSendResult> SendSmtpEmailAsync(string host, string toEmail, string orderRef, string htmlBody)
    {
        try
        {
            var port = int.TryParse(_configuration["SMTP:Port"] ?? _configuration["SMTP_PORT"], out var p) ? p : 587;
            var user = _configuration["SMTP:Username"] ?? _configuration["SMTP_USER"];
            var pass = _configuration["SMTP:Password"] ?? _configuration["SMTP_PASS"];
            var fromAddress = _configuration["SMTP:FromAddress"] ?? "noreply@alltech.et";

            using var client = new SmtpClient(host, port)
            {
                EnableSsl = port == 587 || port == 465,
                Credentials = !string.IsNullOrWhiteSpace(user) ? new NetworkCredential(user, pass) : null
            };

            using var message = new MailMessage
            {
                From = new MailAddress(fromAddress, "AllTech Receipts"),
                Subject = $"Payment Receipt: {orderRef}",
                Body = htmlBody,
                IsBodyHtml = true
            };
            message.To.Add(toEmail);

            await client.SendMailAsync(message);
            _logger.LogInformation("Receipt email sent successfully to {Email}", toEmail);
            return new EmailSendResult(true, $"email_{Guid.NewGuid():N}", null);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send receipt email to {Email}", toEmail);
            return new EmailSendResult(false, null, ex.Message);
        }
    }

    public static string GenerateReceiptHtml(EmailReceiptRequest r)
    {
        var amountFormatted = (r.AmountMinorUnits / 100.0).ToString("N2");
        return $@"<!DOCTYPE html>
<html>
<head><meta charset='utf-8'><title>Payment Receipt</title></head>
<body style='font-family:-apple-system,BlinkMacSystemFont,Segoe UI,Roboto,sans-serif;background-color:#f8fafc;padding:24px;margin:0;'>
  <div style='max-width:540px;margin:0 auto;background:#ffffff;border-radius:12px;border:1px solid #e2e8f0;overflow:hidden;'>
    <div style='background:#0f172a;color:#ffffff;padding:24px;text-align:center;'>
      <h2 style='margin:0;font-size:20px;font-weight:700;'>AllTech Payment Receipt</h2>
      <p style='margin:4px 0 0;color:#94a3b8;font-size:13px;'>Transaction Confirmed</p>
    </div>
    <div style='padding:24px;'>
      <div style='text-align:center;margin-bottom:24px;'>
        <div style='font-size:32px;font-weight:800;color:#0f172a;'>{amountFormatted} {r.Currency}</div>
        <div style='color:#16a34a;font-size:13px;font-weight:600;margin-top:4px;'>✓ Paid Successfully</div>
      </div>
      <table style='width:100%;border-collapse:collapse;font-size:14px;color:#334155;'>
        <tr style='border-bottom:1px solid #f1f5f9;'><td style='padding:10px 0;color:#64748b;'>Merchant</td><td style='padding:10px 0;text-align:right;font-weight:600;'>{r.MerchantName}</td></tr>
        <tr style='border-bottom:1px solid #f1f5f9;'><td style='padding:10px 0;color:#64748b;'>Order Reference</td><td style='padding:10px 0;text-align:right;font-weight:600;'>{r.OrderReference}</td></tr>
        <tr style='border-bottom:1px solid #f1f5f9;'><td style='padding:10px 0;color:#64748b;'>Payment Method</td><td style='padding:10px 0;text-align:right;font-weight:600;'>{r.PaymentMethod}</td></tr>
        <tr style='border-bottom:1px solid #f1f5f9;'><td style='padding:10px 0;color:#64748b;'>Date & Time</td><td style='padding:10px 0;text-align:right;font-weight:600;'>{r.PaidAtUtc:yyyy-MM-dd HH:mm:ss} UTC</td></tr>
      </table>
    </div>
    <div style='background:#f8fafc;padding:16px;text-align:center;font-size:12px;color:#94a3b8;border-top:1px solid #e2e8f0;'>
      Thank you for your payment. Processed securely via ALL-Tech Payment.
    </div>
  </div>
</body>
</html>";
    }
}
