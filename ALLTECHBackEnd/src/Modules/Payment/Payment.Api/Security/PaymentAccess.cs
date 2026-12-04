using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Payments.Implementation.Security;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Authorization;
using AllTech.Shared.Security;

namespace AllTech.Payments.Api.Security;

/// <summary>Who may call a Payment API route.</summary>
[Flags]
public enum PaymentCallers
{
    None = 0,

    /// <summary>Anyone: the hosted checkout page and provider callbacks. See <see cref="PaymentAccessAttribute.PublicTokenArgument"/>.</summary>
    Public = 1,

    /// <summary>Another AllTech module with the service-to-service key (X-Internal-Key).</summary>
    Service = 2,

    /// <summary>A signed-in staff user, holding <see cref="PaymentAccessAttribute.StaffPermission"/> when set.</summary>
    Staff = 4,

    /// <summary>A merchant's server with its secret API key (sk_test_… / sk_live_…), for that merchant's own data only.</summary>
    MerchantKey = 8
}

/// <summary>Where the merchant a request concerns comes from, so a merchant key can only reach its own data.</summary>
public enum PaymentMerchantSource
{
    /// <summary>No merchant to match: merchant keys are not accepted.</summary>
    None,

    /// <summary>The action's <c>merchantId</c> argument (route or query).</summary>
    MerchantIdArgument,

    /// <summary>The payment intent named by the action's <c>id</c> or <c>intentId</c> argument (id or checkout token).</summary>
    IntentArgument,

    /// <summary>The <see cref="CreatePaymentIntentRequestDto.MerchantId"/> of the request body (filled in from the key when empty).</summary>
    CreateIntentBody,

    /// <summary>The intent named by <see cref="CreateCheckoutSessionRequestDto.PaymentIntentId"/>.</summary>
    CheckoutSessionBody
}

/// <summary>
/// Declares who may call a Payment API route. Every route reachable through the public web gateway
/// has one: the Payment API trusts no merchant id or payment id on its own.
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = false)]
public sealed class PaymentAccessAttribute(PaymentCallers callers) : Attribute, IFilterFactory
{
    public PaymentCallers Callers { get; } = callers;

    public string? StaffPermission { get; init; }

    public PaymentMerchantSource Merchant { get; init; } = PaymentMerchantSource.None;

    /// <summary>
    /// When set, public callers are only accepted when this argument is a checkout token (the hosted
    /// checkout page always uses one); a raw payment id needs an authorized caller.
    /// </summary>
    public string? PublicTokenArgument { get; init; }

    public bool IsReusable => false;

    public IFilterMetadata CreateInstance(IServiceProvider serviceProvider)
        => new PaymentAccessFilter(this);
}

internal sealed class PaymentAccessFilter(PaymentAccessAttribute rule) : IAsyncActionFilter
{
    public const string StaffUserType = "Staff";

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var http = context.HttpContext;
        var services = http.RequestServices;

        if (rule.Callers.HasFlag(PaymentCallers.Public) && PublicAllowed(context))
        {
            await next();
            return;
        }

        if (rule.Callers.HasFlag(PaymentCallers.Service) &&
            InternalApiKey.IsValid(http.Request, services.GetRequiredService<IConfiguration>(), services.GetRequiredService<IHostEnvironment>()))
        {
            await next();
            return;
        }

        var user = http.User;
        if (rule.Callers.HasFlag(PaymentCallers.Staff) && user.Identity?.IsAuthenticated == true &&
            user.HasClaim("user_type", StaffUserType))
        {
            if (user.HasClaim(PermissionClaimHelper.MfaSetupRequiredClaim, "true"))
            {
                context.Result = Deny(StatusCodes.Status403Forbidden, "auth.mfa_enrollment_required", "Set up two-factor authentication to continue.");
                return;
            }

            if (rule.StaffPermission is null || user.HasClaim(PermissionClaimHelper.ClaimType, rule.StaffPermission))
            {
                await next();
                return;
            }

            context.Result = Deny(StatusCodes.Status403Forbidden, "auth.forbidden", "You don't have permission to do this.");
            return;
        }

        var apiKey = ApiKeySecurity.ExtractKeyFromRequest(http.Request);
        if (rule.Callers.HasFlag(PaymentCallers.MerchantKey) && rule.Merchant != PaymentMerchantSource.None &&
            !string.IsNullOrWhiteSpace(apiKey))
        {
            var merchants = services.GetRequiredService<IMerchantApiClient>();
            var verification = await merchants.VerifyApiKeyAsync(apiKey, http.RequestAborted);
            if (verification.Unavailable)
            {
                context.Result = Deny(StatusCodes.Status503ServiceUnavailable, "api_key.unavailable", "API keys can't be checked right now. Try again shortly.");
                return;
            }

            if (verification.Key is not { } key)
            {
                context.Result = Deny(StatusCodes.Status401Unauthorized, "api_key.invalid", "The API key is not valid.");
                return;
            }

            if (await OwnsResourceAsync(context, key, services))
            {
                await next();
                return;
            }

            // Same answer as for a payment that doesn't exist: never confirm another merchant's ids.
            context.Result = Deny(StatusCodes.Status404NotFound, "resource.not_found", "Not found.");
            return;
        }

        var presentedCredentials = user.Identity?.IsAuthenticated == true || !string.IsNullOrWhiteSpace(apiKey) ||
                                   http.Request.Headers.ContainsKey(InternalApiKey.HeaderName);
        context.Result = presentedCredentials
            ? Deny(StatusCodes.Status403Forbidden, "auth.forbidden", "You don't have access to this.")
            : Deny(StatusCodes.Status401Unauthorized, "auth.required", "Sign in or send an API key.");
    }

    private bool PublicAllowed(ActionExecutingContext context)
    {
        if (rule.PublicTokenArgument is null)
        {
            return true;
        }

        // Checkout tokens are opaque; a raw payment id is not something the checkout page ever sends.
        return context.ActionArguments.TryGetValue(rule.PublicTokenArgument, out var value) &&
               value is string text && !Guid.TryParse(text, out _) && CheckoutLinkCipher.TryDecrypt(text) is not null;
    }

    private async Task<bool> OwnsResourceAsync(ActionExecutingContext context, VerifiedApiKeyDto key, IServiceProvider services)
    {
        var args = context.ActionArguments;
        switch (rule.Merchant)
        {
            case PaymentMerchantSource.MerchantIdArgument:
                return args.TryGetValue("merchantId", out var m) && m is Guid merchantId && merchantId == key.MerchantId;

            case PaymentMerchantSource.IntentArgument:
            {
                var raw = args.TryGetValue("id", out var a) ? a : args.TryGetValue("intentId", out var b) ? b : null;
                var intentId = raw switch
                {
                    Guid g => g,
                    string s when Guid.TryParse(s, out var g) => g,
                    string s => CheckoutLinkCipher.TryDecrypt(s),
                    _ => null
                };
                return intentId is Guid id && await IntentMerchantAsync(services, id) == key.MerchantId;
            }

            case PaymentMerchantSource.CreateIntentBody:
            {
                var entry = args.FirstOrDefault(kv => kv.Value is CreatePaymentIntentRequestDto);
                if (entry.Value is not CreatePaymentIntentRequestDto request)
                {
                    return false;
                }

                if (request.MerchantId == Guid.Empty)
                {
                    // The key says which merchant is creating the payment.
                    args[entry.Key] = request with { MerchantId = key.MerchantId };
                    return true;
                }

                return request.MerchantId == key.MerchantId;
            }

            case PaymentMerchantSource.CheckoutSessionBody:
                return args.Values.OfType<CreateCheckoutSessionRequestDto>().FirstOrDefault() is { } session &&
                       await IntentMerchantAsync(services, session.PaymentIntentId) == key.MerchantId;

            default:
                return false;
        }
    }

    private static async Task<Guid?> IntentMerchantAsync(IServiceProvider services, Guid intentId)
        => await services.GetRequiredService<PaymentDbContext>().PaymentIntents
            .AsNoTracking()
            .Where(i => i.Id == intentId)
            .Select(i => (Guid?)i.MerchantId)
            .FirstOrDefaultAsync();

    private static ObjectResult Deny(int status, string code, string message)
        => new(ApiResponse<object>.Fail(code, message)) { StatusCode = status };
}
