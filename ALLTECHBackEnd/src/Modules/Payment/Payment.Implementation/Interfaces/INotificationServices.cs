using System;
using System.Threading;
using System.Threading.Tasks;

namespace AllTech.Payments.Implementation.Interfaces;

public record SmsMessageRequest(
    string PhoneNumber,
    string Message,
    string? SenderId = null);

public record SmsSendResult(
    bool Success,
    string? MessageId,
    string? Error);

public record EmailReceiptRequest(
    string ToEmail,
    string CustomerName,
    string MerchantName,
    string OrderReference,
    long AmountMinorUnits,
    string Currency,
    string PaymentMethod,
    DateTime PaidAtUtc,
    string? ReceiptUrl = null);

public record EmailSendResult(
    bool Success,
    string? MessageId,
    string? Error);

public record NotificationDispatchResult(
    bool SmsSent,
    string? SmsError,
    bool EmailSent,
    string? EmailError);

public interface ISmsSender
{
    Task<SmsSendResult> SendSmsAsync(SmsMessageRequest request, CancellationToken cancellationToken = default);
}

public interface IEmailReceiptSender
{
    Task<EmailSendResult> SendReceiptAsync(EmailReceiptRequest request, CancellationToken cancellationToken = default);
}

public interface IPaymentNotificationService
{
    Task<NotificationDispatchResult> SendPaymentReceiptAsync(Guid paymentIntentId, CancellationToken cancellationToken = default);
    Task<NotificationDispatchResult> ResendReceiptAsync(Guid paymentIntentId, string? overridePhone = null, string? overrideEmail = null, CancellationToken cancellationToken = default);
}
