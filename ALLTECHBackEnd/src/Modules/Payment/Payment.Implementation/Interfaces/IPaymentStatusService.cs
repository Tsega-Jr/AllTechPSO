using System;
using System.Threading;
using System.Threading.Tasks;
using AllTech.Payments.Implementation.DTOs;

namespace AllTech.Payments.Implementation.Interfaces;

public interface IPaymentStatusService
{
    /// <summary>
    /// Queries the live payment status from the originating provider.
    /// Only Telebirr performs a real external query.
    /// Other providers return an "unsupported" response — IsPaid is never fabricated.
    /// </summary>
    /// <param name="refOrId">PaymentIntent GUID or MerchantOrderId string.</param>
    /// <param name="merchantId">Authenticated merchant — used for ownership verification.</param>
    Task<PaymentStatusInquiryDto> InquireStatusAsync(
        string refOrId,
        Guid merchantId,
        CancellationToken cancellationToken = default);
}
