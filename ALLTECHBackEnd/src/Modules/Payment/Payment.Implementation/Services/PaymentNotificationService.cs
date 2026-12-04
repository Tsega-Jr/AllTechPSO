using System;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Payments.Infrastructure.Models;

namespace AllTech.Payments.Implementation.Services;

public class PaymentNotificationService : IPaymentNotificationService
{
    private readonly PaymentDbContext _dbContext;
    private readonly ISmsSender _smsSender;
    private readonly IEmailReceiptSender _emailReceiptSender;
    private readonly ILogger<PaymentNotificationService> _logger;

    public PaymentNotificationService(
        PaymentDbContext dbContext,
        ISmsSender smsSender,
        IEmailReceiptSender emailReceiptSender,
        ILogger<PaymentNotificationService> logger)
    {
        _dbContext = dbContext;
        _smsSender = smsSender;
        _emailReceiptSender = emailReceiptSender;
        _logger = logger;
    }

    public async Task<NotificationDispatchResult> SendPaymentReceiptAsync(
        Guid paymentIntentId, CancellationToken cancellationToken = default)
    {
        return await ResendReceiptAsync(paymentIntentId, null, null, cancellationToken);
    }

    public async Task<NotificationDispatchResult> ResendReceiptAsync(
        Guid paymentIntentId, string? overridePhone = null, string? overrideEmail = null, CancellationToken cancellationToken = default)
    {
        var intent = await _dbContext.PaymentIntents
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == paymentIntentId, cancellationToken);

        if (intent == null)
        {
            _logger.LogWarning("Cannot send receipt: PaymentIntent {Id} not found", paymentIntentId);
            return new NotificationDispatchResult(false, "PaymentIntent not found", false, "PaymentIntent not found");
        }

        var customer = await ResolveCustomerAsync(intent.CustomerId, cancellationToken);
        var phone = overridePhone ?? ResolveCustomerPhone(intent, customer);
        var email = overrideEmail ?? ResolveCustomerEmail(intent, customer);

        bool smsSent = false;
        string? smsError = null;
        bool emailSent = false;
        string? emailError = null;

        if (!string.IsNullOrWhiteSpace(phone))
        {
            var smsResult = await DispatchSmsReceiptAsync(intent, phone, cancellationToken);
            smsSent = smsResult.Success;
            smsError = smsResult.Error;
        }

        if (!string.IsNullOrWhiteSpace(email))
        {
            var emailResult = await DispatchEmailReceiptAsync(intent, email, customer?.Name, cancellationToken);
            emailSent = emailResult.Success;
            emailError = emailResult.Error;
        }

        return new NotificationDispatchResult(smsSent, smsError, emailSent, emailError);
    }

    private async Task<Customer?> ResolveCustomerAsync(Guid? customerId, CancellationToken cancellationToken)
    {
        if (!customerId.HasValue || customerId.Value == Guid.Empty) return null;
        return await _dbContext.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == customerId.Value, cancellationToken);
    }

    private static string? ResolveCustomerPhone(PaymentIntent intent, Customer? customer)
    {
        if (!string.IsNullOrWhiteSpace(customer?.Phone)) return customer.Phone;
        return ExtractMetadataProperty(intent.Metadata, "customerPhone", "phone", "msisdn");
    }

    private static string? ResolveCustomerEmail(PaymentIntent intent, Customer? customer)
    {
        if (!string.IsNullOrWhiteSpace(customer?.Email)) return customer.Email;
        return ExtractMetadataProperty(intent.Metadata, "customerEmail", "email");
    }

    private static string? ExtractMetadataProperty(string? metadataJson, params string[] propertyNames)
    {
        if (string.IsNullOrWhiteSpace(metadataJson)) return null;
        try
        {
            using var doc = JsonDocument.Parse(metadataJson);
            foreach (var prop in propertyNames)
            {
                if (doc.RootElement.TryGetProperty(prop, out var elem) && elem.ValueKind == JsonValueKind.String)
                {
                    var val = elem.GetString();
                    if (!string.IsNullOrWhiteSpace(val)) return val;
                }
            }
        }
        catch
        {
            // Invalid JSON metadata is safely ignored
        }
        return null;
    }

    private async Task<SmsSendResult> DispatchSmsReceiptAsync(
        PaymentIntent intent, string phone, CancellationToken cancellationToken)
    {
        var amountEtb = (intent.Amount / 100.0).ToString("N2");
        var orderRef = intent.MerchantOrderId ?? ExtractMetadataProperty(intent.Metadata, "orderReference") ?? intent.Id.ToString()[..8];
        var merchantName = ExtractMetadataProperty(intent.Metadata, "merchantName") ?? "AllTech Merchant";

        var message = $"Your payment of {amountEtb} {intent.Currency} to {merchantName} succeeded. Order: {orderRef}. Thank you for using AllTech.";
        return await _smsSender.SendSmsAsync(new SmsMessageRequest(phone, message), cancellationToken);
    }

    private async Task<EmailSendResult> DispatchEmailReceiptAsync(
        PaymentIntent intent, string email, string? customerName, CancellationToken cancellationToken)
    {
        var merchantName = ExtractMetadataProperty(intent.Metadata, "merchantName") ?? "AllTech Merchant";
        var orderRef = intent.MerchantOrderId ?? ExtractMetadataProperty(intent.Metadata, "orderReference") ?? intent.Id.ToString()[..8];
        var method = ExtractMetadataProperty(intent.Metadata, "selectedProvider", "provider") ?? "Electronic Payment";

        var request = new EmailReceiptRequest(
            email, customerName ?? "Valued Customer", merchantName, orderRef, intent.Amount, intent.Currency, method, DateTime.UtcNow);

        return await _emailReceiptSender.SendReceiptAsync(request, cancellationToken);
    }
}
