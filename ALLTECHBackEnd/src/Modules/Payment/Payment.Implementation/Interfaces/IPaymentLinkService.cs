using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Shared.Http;

namespace AllTech.Payments.Implementation.Interfaces;

public interface IPaymentLinkService
{
    Task<IReadOnlyList<PaymentLinkDto>> ListAsync(
        Guid merchantId,
        CancellationToken cancellationToken = default);

    Task<PagedResult<PaymentLinkDto>> ListPagedAsync(
        Guid merchantId,
        int page,
        int pageSize,
        string? status,
        CancellationToken cancellationToken = default);

    Task<PaymentLinkDto> GetAsync(
        Guid merchantId,
        Guid paymentLinkId,
        CancellationToken cancellationToken = default);

    Task<PaymentLinkDto> CreateAsync(
        Guid merchantId,
        CreatePaymentLinkRequestDto request,
        CancellationToken cancellationToken = default);

    Task<PaymentLinkDto> SetStatusAsync(
        Guid merchantId,
        Guid paymentLinkId,
        string status,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Customer-facing: validates the link and mints a PaymentIntent with the stored amount.
    /// </summary>
    Task<PaymentLinkCheckoutDto> OpenCheckoutAsync(
        string slug,
        CancellationToken cancellationToken = default);
}
