using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using AllTech.Payments.Implementation.Providers.DTOs;
using AllTech.Payments.Infrastructure.Enums.Providers;

namespace AllTech.Payments.Implementation.Providers.ProviderAdapters;

/// <summary>
/// Contract every provider adapter implements. Add provider-specific charge / query /
/// refund / payout members here without touching the payment engine.
/// Planned adapters: TelebirrAdapter, MPesaAdapter, CbeBirrAdapter, BankAdapter.
/// </summary>
public interface IProviderAdapter
{
    string ProviderCode { get; }
    ProviderType ProviderType { get; }

    Task<CreatePaymentResultDto> CreatePaymentAsync(
        CreatePaymentRequestDto request,
        CancellationToken cancellationToken = default);

    Task<ProviderPaymentStatusDto> QueryPaymentAsync(
        string providerReference,
        CancellationToken cancellationToken = default);

    Task<ProviderEventDto> ParseWebhookAsync(
        string rawBody,
        IHeaderDictionary headers,
        CancellationToken cancellationToken = default);
}