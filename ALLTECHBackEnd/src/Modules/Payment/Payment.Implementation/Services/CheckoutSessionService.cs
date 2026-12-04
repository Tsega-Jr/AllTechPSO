using System;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Payments.Infrastructure.Models;
using AllTech.Shared.Exceptions;
using Microsoft.AspNetCore.Http;

namespace AllTech.Payments.Implementation.Services;

/// <summary>
/// Creates and resolves short-lived checkout sessions.
/// A session wraps a PaymentIntent behind an opaque token so that
/// the hosted checkout page never exposes raw internal IDs.
///
/// Owner: Rehimet Ahimed (Tk 2–13)
/// Tables: payment.checkout_sessions → payment.payment_intents
/// </summary>
public class CheckoutSessionService : ICheckoutSessionService
{
    private readonly PaymentDbContext _db;
    private readonly ILogger<CheckoutSessionService> _logger;

    private const int MaxExpirationMinutes = 60;
    private const int DefaultExpirationMinutes = 30;
    private const int TokenByteLength = 32;

    public CheckoutSessionService(
        PaymentDbContext db,
        ILogger<CheckoutSessionService> logger)
    {
        _db = db;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<CheckoutSessionDto> CreateSessionAsync(
        CreateCheckoutSessionRequestDto request,
        CancellationToken cancellationToken = default)
    {
        // Validate the referenced payment intent exists
        var intent = await _db.PaymentIntents
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == request.PaymentIntentId, cancellationToken);

        if (intent is null)
        {
            throw new DomainException(
                StatusCodes.Status404NotFound,
                "checkout.intent_not_found",
                $"Payment intent '{request.PaymentIntentId}' not found.");
        }

        // Clamp expiration
        var ttl = Math.Clamp(
            request.ExpirationMinutes > 0 ? request.ExpirationMinutes : DefaultExpirationMinutes,
            1,
            MaxExpirationMinutes);

        // Generate cryptographically random URL-safe token
        var tokenBytes = RandomNumberGenerator.GetBytes(TokenByteLength);
        var token = Convert.ToBase64String(tokenBytes)
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');

        var session = new CheckoutSession
        {
            Token = token,
            PaymentIntentId = request.PaymentIntentId,
            BrandingJson = request.BrandingJson,
            Status = CheckoutSessionStatus.Active,
            ExpiresAtUtc = DateTime.UtcNow.AddMinutes(ttl)
        };

        _db.CheckoutSessions.Add(session);
        await _db.SaveChangesAsync(cancellationToken);

        _logger.LogInformation(
            "Created checkout session {SessionId} for intent {IntentId}, expires {Expiry}",
            session.Id, intent.Id, session.ExpiresAtUtc);

        return MapToDto(session, intent);
    }

    /// <inheritdoc/>
    public async Task<CheckoutSessionDto?> ResolveSessionAsync(
        string token,
        CancellationToken cancellationToken = default)
    {
        var session = await _db.CheckoutSessions
            .Include(s => s.PaymentIntent)
            .FirstOrDefaultAsync(s => s.Token == token, cancellationToken);

        if (session is null) return null;

        // Auto-expire if past TTL
        if (session.Status == CheckoutSessionStatus.Active &&
            session.ExpiresAtUtc <= DateTime.UtcNow)
        {
            session.Status = CheckoutSessionStatus.Expired;
            await _db.SaveChangesAsync(cancellationToken);
        }

        return session.PaymentIntent is null ? null : MapToDto(session, session.PaymentIntent);
    }

    /// <inheritdoc/>
    public async Task CompleteSessionAsync(
        string token,
        CancellationToken cancellationToken = default)
    {
        var session = await _db.CheckoutSessions
            .FirstOrDefaultAsync(s => s.Token == token, cancellationToken);

        if (session is null) return;

        session.Status = CheckoutSessionStatus.Completed;
        session.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
    }

    // ── Private ──────────────────────────────────────────────────────────

    private static CheckoutSessionDto MapToDto(CheckoutSession session, PaymentIntent intent) => new()
    {
        Id = session.Id,
        Token = session.Token,
        PaymentIntentId = session.PaymentIntentId,
        Status = session.Status,
        ExpiresAtUtc = session.ExpiresAtUtc,
        CreatedAtUtc = session.CreatedAtUtc,
        CheckoutUrl = $"/checkout/{session.Token}",

        // Flat intent fields for the checkout UI
        Title = intent.Title ?? intent.Description ?? string.Empty,
        AmountMinorUnits = intent.AmountMinorUnits,
        Currency = intent.Currency,
        IntentStatus = Enum.TryParse<AllTech.Payments.Infrastructure.Enums.PaymentIntentStatus>(intent.Status, true, out var parsedStatus)
            ? parsedStatus
            : (intent.Status.Equals("succeeded", StringComparison.OrdinalIgnoreCase) ? AllTech.Payments.Infrastructure.Enums.PaymentIntentStatus.Success : AllTech.Payments.Infrastructure.Enums.PaymentIntentStatus.Pending)
    };
}
