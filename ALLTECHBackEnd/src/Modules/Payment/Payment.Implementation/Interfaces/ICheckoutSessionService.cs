using System;
using System.Threading;
using System.Threading.Tasks;
using AllTech.Payments.Implementation.DTOs;

namespace AllTech.Payments.Implementation.Interfaces;

public interface ICheckoutSessionService
{
    /// <summary>
    /// Creates a new checkout session from an existing PaymentIntent.
    /// Returns the session token used in the hosted checkout URL.
    /// </summary>
    Task<CheckoutSessionDto> CreateSessionAsync(
        CreateCheckoutSessionRequestDto request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Resolves a session token back to the session + intent data.
    /// Returns null if the token is invalid, expired, or already completed.
    /// </summary>
    Task<CheckoutSessionDto?> ResolveSessionAsync(
        string token,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Marks a session as completed (payment finished) or expired.
    /// </summary>
    Task CompleteSessionAsync(
        string token,
        CancellationToken cancellationToken = default);
}
