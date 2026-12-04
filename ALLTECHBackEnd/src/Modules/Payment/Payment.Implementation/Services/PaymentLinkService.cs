using System.Net.Mail;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Payments.Infrastructure.Models;
using AllTech.Shared.Exceptions;
using AllTech.Shared.Http;

namespace AllTech.Payments.Implementation.Services;

public class PaymentLinkService : IPaymentLinkService
{
    private readonly IEnvironmentContext? _environmentContext;
    private const string ActiveStatus = "active";
    private const string DisabledStatus = "disabled";
    private const int MinPhoneDigits = 9;

    private readonly PaymentDbContext _dbContext;
    private readonly IPaymentIntentService _paymentIntentService;
    private readonly ICheckoutSessionService _checkoutSessionService;
    private readonly ISmsSender _smsSender;
    private readonly IEmailReceiptSender _emailSender;
    private readonly ILogger<PaymentLinkService> _logger;

    public PaymentLinkService(
        PaymentDbContext dbContext,
        IPaymentIntentService paymentIntentService,
        ICheckoutSessionService checkoutSessionService,
        ISmsSender smsSender,
        IEmailReceiptSender emailSender,
        ILogger<PaymentLinkService> logger,
        IEnvironmentContext? environmentContext = null)
    {
        _environmentContext = environmentContext;
        _dbContext = dbContext;
        _paymentIntentService = paymentIntentService;
        _checkoutSessionService = checkoutSessionService;
        _smsSender = smsSender;
        _emailSender = emailSender;
        _logger = logger;
    }

    public async Task<IReadOnlyList<PaymentLinkDto>> ListAsync(
        Guid merchantId,
        CancellationToken cancellationToken = default)
    {
        var isSandbox = _environmentContext?.IsSandbox == true;
        var links = await _dbContext.PaymentLinks
            .AsNoTracking()
            .Include(l => l.LineItems)
            .Include(l => l.Invites)
            .Where(l => l.MerchantId == merchantId && l.IsSandbox == isSandbox)
            .OrderByDescending(l => l.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        var now = DateTime.UtcNow;
        return links.Select(l => ToDto(l, now)).ToList();
    }

    public async Task<PagedResult<PaymentLinkDto>> ListPagedAsync(
        Guid merchantId,
        int page,
        int pageSize,
        string? status,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _dbContext.PaymentLinks
            .AsNoTracking()
            .Include(l => l.LineItems)
            .Include(l => l.Invites)
            .Where(l => l.MerchantId == merchantId);

        var now = DateTime.UtcNow;

        // Status filter — effective status includes "expired" computed from ExpiresAtUtc
        if (!string.IsNullOrWhiteSpace(status))
        {
            var normalized = status.Trim().ToLowerInvariant();
            query = normalized switch
            {
                "expired" => query.Where(l => l.ExpiresAtUtc != null && l.ExpiresAtUtc <= now),
                "active"  => query.Where(l => l.Status == "active" && (l.ExpiresAtUtc == null || l.ExpiresAtUtc > now)),
                _         => query.Where(l => l.Status == normalized)
            };
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var totalPages = (int)Math.Ceiling(totalCount / (double)pageSize);

        var links = await query
            .OrderByDescending(l => l.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var items = links.Select(l => ToDto(l, now)).ToList();
        return new PagedResult<PaymentLinkDto>(page, pageSize, totalCount, totalPages, items);
    }

    public async Task<PaymentLinkDto> GetAsync(
        Guid merchantId,
        Guid paymentLinkId,
        CancellationToken cancellationToken = default)
    {
        var link = await FindForMerchantAsync(merchantId, paymentLinkId, cancellationToken);
        return ToDto(link, DateTime.UtcNow);
    }

    public async Task<PaymentLinkDto> CreateAsync(
        Guid merchantId,
        CreatePaymentLinkRequestDto request,
        CancellationToken cancellationToken = default)
    {
        var mode = (request.Mode ?? string.Empty).Trim().ToLowerInvariant();
        if (mode is not ("basic" or "detailed"))
            throw Invalid("paymentlink.invalid_mode", "Mode must be 'basic' or 'detailed'.");

        var currency = string.IsNullOrWhiteSpace(request.Currency)
            ? "ETB"
            : request.Currency.Trim().ToUpperInvariant();
        if (currency.Length != 3)
            throw Invalid("paymentlink.invalid_currency", "Currency must be a 3-letter ISO code.");

        var title = request.Title?.Trim();
        if (string.IsNullOrWhiteSpace(title))
            throw Invalid("paymentlink.title_required", "Title is required.");

        if (request.ExpiresAtUtc is { } expiresAt && expiresAt <= DateTime.UtcNow)
            throw Invalid("paymentlink.invalid_expiry", "Expiry must be in the future.");

        if (request.MaxUses is { } maxUses && maxUses < 1)
            throw Invalid("paymentlink.invalid_max_uses", "Max uses must be at least 1.");

        var lineItems = new List<PaymentLinkLineItem>();
        long amount;

        if (mode == "detailed")
        {
            var requestedItems = request.LineItems ?? [];
            if (requestedItems.Count == 0)
                throw Invalid("paymentlink.line_items_required", "Detailed links need at least one line item.");

            foreach (var item in requestedItems)
            {
                if (string.IsNullOrWhiteSpace(item.Label))
                    throw Invalid("paymentlink.line_item_label", "Each line item needs a label.");
                if (item.AmountMinorUnits <= 0)
                    throw Invalid("paymentlink.line_item_amount", "Each line item amount must be greater than zero.");
                if (item.Quantity < 1)
                    throw Invalid("paymentlink.line_item_quantity", "Each line item quantity must be at least 1.");

                lineItems.Add(new PaymentLinkLineItem
                {
                    Label = item.Label.Trim(),
                    AmountMinorUnits = item.AmountMinorUnits,
                    Quantity = item.Quantity
                });
            }

            // Detailed links are priced from their breakdown, never from a client-supplied total.
            amount = lineItems.Sum(i => i.AmountMinorUnits * i.Quantity);
        }
        else
        {
            amount = request.Amount;
        }

        if (amount <= 0)
            throw Invalid("paymentlink.invalid_amount", "Payment link amount must be greater than zero.");

        var invites = new List<PaymentLinkInvite>();
        foreach (var invite in request.Invites ?? [])
        {
            var email = string.IsNullOrWhiteSpace(invite.Email) ? null : invite.Email.Trim();
            var phone = string.IsNullOrWhiteSpace(invite.Phone) ? null : invite.Phone.Trim();

            if (email is null && phone is null)
                throw Invalid("paymentlink.invite_contact_required", "Each invite needs an email or phone number.");
            if (email is not null && !MailAddress.TryCreate(email, out _))
                throw Invalid("paymentlink.invite_email_invalid", $"Invalid invite email '{email}'.");
            if (phone is not null && phone.Count(char.IsDigit) < MinPhoneDigits)
                throw Invalid("paymentlink.invite_phone_invalid", $"Invite phone '{phone}' has too few digits.");

            invites.Add(new PaymentLinkInvite
            {
                Name = string.IsNullOrWhiteSpace(invite.Name) ? null : invite.Name.Trim(),
                Email = email,
                Phone = phone
            });
        }

        var link = new PaymentLink
        {
            MerchantId = merchantId,
            IsSandbox = _environmentContext?.IsSandbox == true,
            Slug = await GenerateUniqueSlugAsync(cancellationToken),
            Mode = mode,
            Title = title,
            Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
            ItemType = string.IsNullOrWhiteSpace(request.ItemType) ? null : request.ItemType.Trim(),
            ItemTypeOther = string.IsNullOrWhiteSpace(request.ItemTypeOther) ? null : request.ItemTypeOther.Trim(),
            Amount = amount,
            Currency = currency,
            Status = ActiveStatus,
            ExpiresAtUtc = request.ExpiresAtUtc?.ToUniversalTime(),
            MaxUses = request.MaxUses,
            UsesCount = 0
        };

        foreach (var item in lineItems) link.LineItems.Add(item);
        foreach (var invite in invites) link.Invites.Add(invite);

        _dbContext.PaymentLinks.Add(link);
        await _dbContext.SaveChangesAsync(cancellationToken);

        await DispatchInvitesAsync(link, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return ToDto(link, DateTime.UtcNow);
    }

    public async Task<PaymentLinkDto> SetStatusAsync(
        Guid merchantId,
        Guid paymentLinkId,
        string status,
        CancellationToken cancellationToken = default)
    {
        var normalized = (status ?? string.Empty).Trim().ToLowerInvariant();
        if (normalized is not (ActiveStatus or DisabledStatus))
            throw Invalid("paymentlink.invalid_status", "Status must be 'active' or 'disabled'.");

        var link = await FindForMerchantAsync(merchantId, paymentLinkId, cancellationToken);
        link.Status = normalized;
        link.UpdatedAtUtc = DateTime.UtcNow;

        await _dbContext.SaveChangesAsync(cancellationToken);
        return ToDto(link, DateTime.UtcNow);
    }

    public async Task<PaymentLinkCheckoutDto> OpenCheckoutAsync(
        string slug,
        CancellationToken cancellationToken = default)
    {
        var link = await _dbContext.PaymentLinks
            .AsNoTracking()
            .FirstOrDefaultAsync(l => l.Slug == slug, cancellationToken)
            ?? throw new DomainException(StatusCodes.Status404NotFound, "paymentlink.not_found", "Payment link was not found.");

        EnsureOpenable(link, DateTime.UtcNow);

        // Claim one use atomically so concurrent opens cannot exceed MaxUses.
        var now = DateTime.UtcNow;
        var claimed = await _dbContext.PaymentLinks
            .Where(l => l.Id == link.Id
                        && l.Status == ActiveStatus
                        && (l.ExpiresAtUtc == null || l.ExpiresAtUtc > now)
                        && (l.MaxUses == null || l.UsesCount < l.MaxUses))
            .ExecuteUpdateAsync(s => s
                .SetProperty(l => l.UsesCount, l => l.UsesCount + 1)
                .SetProperty(l => l.LastUsedAtUtc, now), cancellationToken);

        if (claimed == 0)
        {
            var current = await _dbContext.PaymentLinks
                .AsNoTracking()
                .FirstOrDefaultAsync(l => l.Id == link.Id, cancellationToken);
            if (current is not null) EnsureOpenable(current, DateTime.UtcNow);

            throw new DomainException(StatusCodes.Status409Conflict, "paymentlink.changed", "Payment link changed while opening checkout. Try again.");
        }

        PaymentIntentDto intent;
        try
        {
            intent = await _paymentIntentService.CreateIntentAsync(new CreatePaymentIntentRequestDto
            {
                MerchantId = link.MerchantId,
                IdempotencyKey = $"paymentlink:{link.Id:N}:{Guid.NewGuid():N}",
                Description = link.Title,
                Amount = link.Amount,
                Currency = link.Currency
            }, cancellationToken);
        }
        catch
        {
            // Give the use back so a failed intent does not consume the link's cap.
            await _dbContext.PaymentLinks
                .Where(l => l.Id == link.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(l => l.UsesCount, l => l.UsesCount - 1), CancellationToken.None);
            throw;
        }

        // Stamp PaymentLinkId on the intent for traceability.
        await _dbContext.PaymentIntents
            .Where(i => i.Id == intent.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.PaymentLinkId, link.Id), CancellationToken.None);

        // Create an opaque CheckoutSession so the raw intent ID is not exposed in the URL.
        CheckoutSessionDto session;
        try
        {
            session = await _checkoutSessionService.CreateSessionAsync(new CreateCheckoutSessionRequestDto
            {
                PaymentIntentId = intent.Id,
                ExpirationMinutes = 30
            }, cancellationToken);
        }
        catch (Exception ex)
        {
            // Session creation failure must not consume the link's usage cap.
            _logger.LogError(ex, "Failed to create checkout session for payment link {LinkId}", link.Id);
            await _dbContext.PaymentLinks
                .Where(l => l.Id == link.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(l => l.UsesCount, l => l.UsesCount - 1), CancellationToken.None);
            throw;
        }

        // Build the checkout URL from the session token.
        var checkoutBaseUrl = Environment.GetEnvironmentVariable("AllTech_CHECKOUT_URL") ?? "http://localhost:7074";
        var sessionUrl = $"{checkoutBaseUrl}/checkout/{session.Token}";

        return new PaymentLinkCheckoutDto(
            intent.Id,
            sessionUrl,
            link.Title,
            link.Amount,
            link.Currency);
    }

    private async Task<PaymentLink> FindForMerchantAsync(
        Guid merchantId,
        Guid paymentLinkId,
        CancellationToken cancellationToken)
    {
        return await _dbContext.PaymentLinks
            .Include(l => l.LineItems)
            .Include(l => l.Invites)
            .FirstOrDefaultAsync(l => l.Id == paymentLinkId && l.MerchantId == merchantId, cancellationToken)
            ?? throw new DomainException(StatusCodes.Status404NotFound, "paymentlink.not_found", "Payment link was not found.");
    }

    private async Task<string> GenerateUniqueSlugAsync(CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var slug = "pl_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();
            var taken = await _dbContext.PaymentLinks.AnyAsync(l => l.Slug == slug, cancellationToken);
            if (!taken) return slug;
        }

        throw new DomainException(StatusCodes.Status500InternalServerError, "paymentlink.slug_failed", "Could not allocate a payment link slug.");
    }

    private async Task DispatchInvitesAsync(PaymentLink link, CancellationToken cancellationToken)
    {
        var amountText = $"{link.Amount / 100m:0.00} {link.Currency}";
        var message = $"You have a payment request for {link.Title} ({amountText}). Pay here: {BuildUrl(link.Slug)}";

        foreach (var invite in link.Invites)
        {
            // SMS delivery
            if (invite.Phone is not null)
            {
                try
                {
                    var result = await _smsSender.SendSmsAsync(new SmsMessageRequest(invite.Phone, message), cancellationToken);
                    invite.Status = result.Success ? "sent" : "failed";
                    invite.Error = result.Success ? null : result.Error ?? "SMS provider rejected the message.";
                    invite.SentAtUtc = result.Success ? DateTime.UtcNow : null;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "SMS invite failed for payment link {PaymentLinkId}", link.Id);
                    invite.Status = "failed";
                    invite.Error = "SMS delivery failed.";
                }
                continue;
            }

            // Email delivery — uses IEmailReceiptSender (SMTP or simulated when not configured)
            if (invite.Email is not null)
            {
                try
                {
                    var emailResult = await _emailSender.SendReceiptAsync(new EmailReceiptRequest(
                        ToEmail: invite.Email,
                        CustomerName: invite.Name ?? invite.Email,
                        MerchantName: "AllTech Merchant",
                        OrderReference: link.Slug,
                        AmountMinorUnits: link.Amount,
                        Currency: link.Currency,
                        PaymentMethod: "Payment Link",
                        PaidAtUtc: DateTime.UtcNow,
                        ReceiptUrl: BuildUrl(link.Slug)), cancellationToken);

                    invite.Status = emailResult.Success ? "sent" : "failed";
                    invite.Error = emailResult.Success ? null : emailResult.Error ?? "Email delivery failed.";
                    invite.SentAtUtc = emailResult.Success ? DateTime.UtcNow : null;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Email invite failed for payment link {PaymentLinkId} to {Email}", link.Id, invite.Email);
                    invite.Status = "failed";
                    invite.Error = "Email delivery failed.";
                }
                continue;
            }

            // Should not reach here — validated in CreateAsync
            invite.Status = "failed";
            invite.Error = "No contact method available.";
        }
    }

    private static void EnsureOpenable(PaymentLink link, DateTime now)
    {
        if (link.Status == DisabledStatus)
            throw new DomainException(StatusCodes.Status410Gone, "paymentlink.disabled", "This payment link has been disabled.");

        if (link.ExpiresAtUtc is { } expiresAt && expiresAt <= now)
            throw new DomainException(StatusCodes.Status410Gone, "paymentlink.expired", "This payment link has expired.");

        if (link.MaxUses is { } maxUses && link.UsesCount >= maxUses)
            throw new DomainException(StatusCodes.Status410Gone, "paymentlink.max_uses_reached", "This payment link has reached its usage limit.");
    }

    private static string EffectiveStatus(PaymentLink link, DateTime now) =>
        link.Status == ActiveStatus && link.ExpiresAtUtc is { } expiresAt && expiresAt <= now
            ? "expired"
            : link.Status;

    private static string BuildUrl(string slug)
    {
        var checkoutBaseUrl = Environment.GetEnvironmentVariable("AllTech_CHECKOUT_URL") ?? "http://localhost:7074";
        return $"{checkoutBaseUrl}/pay/{slug}";
    }

    private static PaymentLinkDto ToDto(PaymentLink link, DateTime now) => new(
        link.Id,
        link.MerchantId,
        link.Slug,
        BuildUrl(link.Slug),
        link.Title,
        link.Description,
        link.Mode,
        link.Amount,
        link.Currency,
        link.ItemType,
        link.ItemTypeOther,
        link.LineItems
            .OrderBy(i => i.CreatedAtUtc)
            .Select(i => new PaymentLinkLineItemDto(i.Label, i.AmountMinorUnits, i.Quantity))
            .ToList(),
        EffectiveStatus(link, now),
        link.ExpiresAtUtc,
        link.MaxUses,
        link.UsesCount,
        link.LastUsedAtUtc,
        link.Invites
            .OrderBy(i => i.CreatedAtUtc)
            .Select(i => new PaymentLinkInviteDto(i.Id, i.Name, i.Email, i.Phone, i.Status, i.Error, i.SentAtUtc))
            .ToList(),
        link.CreatedAtUtc);

    private static DomainException Invalid(string code, string message) =>
        new(StatusCodes.Status400BadRequest, code, message);
}
