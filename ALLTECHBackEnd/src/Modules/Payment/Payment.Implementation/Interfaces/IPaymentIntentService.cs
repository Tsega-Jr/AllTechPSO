using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using AllTech.Shared.Http;
using AllTech.Payments.Implementation.DTOs;

namespace AllTech.Payments.Implementation.Interfaces;

public interface IPaymentIntentService
{
    Task<PagedResult<PaymentIntentSummaryDto>> ListIntentsAsync(
        PaymentIntentListQuery query,
        CancellationToken cancellationToken = default);

    Task<PaymentIntentDto> CreateIntentAsync(
        CreatePaymentIntentRequestDto request,
        CancellationToken cancellationToken = default);

    Task<PaymentIntentDto?> GetIntentByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<ProcessPaymentResultDto> ProcessPaymentAsync(
        ProcessPaymentRequestDto request,
        CancellationToken cancellationToken = default);

    Task<bool> HandleWebhookNotificationAsync(
        string providerCode,
        string rawBody,
        IHeaderDictionary headers,
        CancellationToken cancellationToken = default);

    Task<PaymentIntentDto> SimulateSucceedAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<PaymentIntentDto> ConfirmPaymentStatusAsync(
        Guid id,
        string status,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Marks an open, unpaid intent whose deadline has passed as expired (with its transition event
    /// and merchant notification). Returns false if it is no longer open, e.g. it was just paid.
    /// </summary>
    Task<bool> ExpireIfUnpaidAsync(Guid id, CancellationToken cancellationToken = default);
}
