using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Payments.Implementation.Services;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Shared.Exceptions;
using AllTech.Shared.Http;
using Xunit;

namespace AllTech.Tests.Unit;

public class PaymentLinkServiceTests
{
    private static readonly Guid MerchantId = Guid.NewGuid();

    private static PaymentDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<PaymentDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new PaymentDbContext(options);
    }

    private static (PaymentLinkService Service, PaymentDbContext Db, RecordingSmsSender Sms) CreateService(
        bool smsSucceeds = true,
        bool emailSucceeds = true)
    {
        var db = CreateDbContext();
        var sms = new RecordingSmsSender(smsSucceeds);
        var email = new RecordingEmailSender(emailSucceeds);
        var service = new PaymentLinkService(
            db,
            new UnusedIntentService(),
            new NullCheckoutSessionService(),
            sms,
            email,
            NullLogger<PaymentLinkService>.Instance);
        return (service, db, sms);
    }

    private static CreatePaymentLinkRequestDto BasicRequest(long amount = 50000) => new(
        Mode: "basic",
        Amount: amount,
        Currency: "ETB",
        Title: "Invoice 42");

    [Fact]
    public async Task Detailed_Link_Is_Priced_From_Line_Items_Not_Client_Amount()
    {
        var (service, _, _) = CreateService();
        var request = new CreatePaymentLinkRequestDto(
            Mode: "detailed",
            Amount: 1,
            Title: "Room deposit",
            LineItems:
            [
                new PaymentLinkLineItemRequestDto("Suite", 200000, 1),
                new PaymentLinkLineItemRequestDto("Breakfast", 25000, 2)
            ]);

        var link = await service.CreateAsync(MerchantId, request);

        Assert.Equal(250000, link.Amount);
        Assert.Equal(2, link.LineItems.Count);
        Assert.StartsWith("pl_", link.Slug);
        Assert.Equal("active", link.Status);
    }

    [Fact]
    public async Task Basic_Link_Requires_Positive_Amount()
    {
        var (service, _, _) = CreateService();

        var ex = await Assert.ThrowsAsync<DomainException>(() => service.CreateAsync(MerchantId, BasicRequest(0)));

        Assert.Equal("paymentlink.invalid_amount", ex.Code);
        Assert.Equal(StatusCodes.Status400BadRequest, ex.StatusCode);
    }

    [Fact]
    public async Task Unknown_Mode_Is_Rejected()
    {
        var (service, _, _) = CreateService();
        var request = BasicRequest() with { Mode = "subscription" };

        var ex = await Assert.ThrowsAsync<DomainException>(() => service.CreateAsync(MerchantId, request));

        Assert.Equal("paymentlink.invalid_mode", ex.Code);
    }

    [Fact]
    public async Task Invite_Without_Contact_Is_Rejected()
    {
        var (service, _, _) = CreateService();
        var request = BasicRequest() with
        {
            Invites = [new PaymentLinkInviteRequestDto(Name: "Abebe")]
        };

        var ex = await Assert.ThrowsAsync<DomainException>(() => service.CreateAsync(MerchantId, request));

        Assert.Equal("paymentlink.invite_contact_required", ex.Code);
    }

    [Fact]
    public async Task Phone_Invite_Is_Sent_And_Email_Only_Invite_Is_Marked_Failed()
    {
        var (service, _, sms) = CreateService();
        var request = BasicRequest() with
        {
            Invites =
            [
                new PaymentLinkInviteRequestDto(Name: "Abebe", Phone: "0911223344"),
                new PaymentLinkInviteRequestDto(Name: "Sara", Email: "sara@example.com")
            ]
        };

        var link = await service.CreateAsync(MerchantId, request);

        Assert.Single(sms.Sent);
        Assert.Equal("0911223344", sms.Sent[0].PhoneNumber);
        Assert.Contains(link.Url, sms.Sent[0].Message);

        var phoneInvite = link.Invites.Single(i => i.Phone == "0911223344");
        Assert.Equal("sent", phoneInvite.Status);
        Assert.NotNull(phoneInvite.SentAtUtc);

        // Email invites now go through IEmailReceiptSender (simulated when SMTP not configured)
        var emailInvite = link.Invites.Single(i => i.Email == "sara@example.com");
        Assert.Equal("sent", emailInvite.Status);
        Assert.NotNull(emailInvite.SentAtUtc);
    }

    [Fact]
    public async Task Failed_Sms_Marks_Invite_Failed_With_Provider_Error()
    {
        var (service, _, _) = CreateService(smsSucceeds: false);
        var request = BasicRequest() with
        {
            Invites = [new PaymentLinkInviteRequestDto(Phone: "0911223344")]
        };

        var link = await service.CreateAsync(MerchantId, request);

        var invite = Assert.Single(link.Invites);
        Assert.Equal("failed", invite.Status);
        Assert.Equal("sms provider down", invite.Error);
    }

    [Fact]
    public async Task Links_Are_Scoped_To_Their_Merchant()
    {
        var (service, _, _) = CreateService();
        var link = await service.CreateAsync(MerchantId, BasicRequest());

        var ex = await Assert.ThrowsAsync<DomainException>(
            () => service.GetAsync(Guid.NewGuid(), link.Id));

        Assert.Equal("paymentlink.not_found", ex.Code);
        Assert.Empty(await service.ListAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task SetStatus_Rejects_Unknown_Status_And_Disables_Link()
    {
        var (service, _, _) = CreateService();
        var link = await service.CreateAsync(MerchantId, BasicRequest());

        var bad = await Assert.ThrowsAsync<DomainException>(
            () => service.SetStatusAsync(MerchantId, link.Id, "archived"));
        Assert.Equal("paymentlink.invalid_status", bad.Code);

        var disabled = await service.SetStatusAsync(MerchantId, link.Id, "disabled");
        Assert.Equal("disabled", disabled.Status);
    }

    [Fact]
    public async Task Checkout_Unknown_Slug_Returns_Not_Found()
    {
        var (service, _, _) = CreateService();

        var ex = await Assert.ThrowsAsync<DomainException>(() => service.OpenCheckoutAsync("pl_missing"));

        Assert.Equal("paymentlink.not_found", ex.Code);
        Assert.Equal(StatusCodes.Status404NotFound, ex.StatusCode);
    }

    [Fact]
    public async Task Checkout_Disabled_Link_Returns_Gone()
    {
        var (service, _, _) = CreateService();
        var link = await service.CreateAsync(MerchantId, BasicRequest());
        await service.SetStatusAsync(MerchantId, link.Id, "disabled");

        var ex = await Assert.ThrowsAsync<DomainException>(() => service.OpenCheckoutAsync(link.Slug));

        Assert.Equal("paymentlink.disabled", ex.Code);
        Assert.Equal(StatusCodes.Status410Gone, ex.StatusCode);
    }

    [Fact]
    public async Task Checkout_Expired_Link_Returns_Gone()
    {
        var (service, db, _) = CreateService();
        var link = await service.CreateAsync(MerchantId, BasicRequest() with
        {
            ExpiresAtUtc = DateTime.UtcNow.AddDays(1)
        });

        var stored = await db.PaymentLinks.SingleAsync(l => l.Id == link.Id);
        stored.ExpiresAtUtc = DateTime.UtcNow.AddMinutes(-1);
        await db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<DomainException>(() => service.OpenCheckoutAsync(link.Slug));

        Assert.Equal("paymentlink.expired", ex.Code);
    }

    [Fact]
    public async Task Checkout_Link_At_Max_Uses_Returns_Gone()
    {
        var (service, db, _) = CreateService();
        var link = await service.CreateAsync(MerchantId, BasicRequest() with { MaxUses = 1 });

        var stored = await db.PaymentLinks.SingleAsync(l => l.Id == link.Id);
        stored.UsesCount = 1;
        await db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<DomainException>(() => service.OpenCheckoutAsync(link.Slug));

        Assert.Equal("paymentlink.max_uses_reached", ex.Code);
    }

    /// <summary>Records SMS requests instead of sending them.</summary>
    private sealed class RecordingSmsSender(bool succeeds) : ISmsSender
    {
        public List<SmsMessageRequest> Sent { get; } = [];

        public Task<SmsSendResult> SendSmsAsync(SmsMessageRequest request, CancellationToken cancellationToken = default)
        {
            Sent.Add(request);
            return Task.FromResult(succeeds
                ? new SmsSendResult(true, "msg-1", null)
                : new SmsSendResult(false, null, "sms provider down"));
        }
    }

    /// <summary>Records email send attempts for tests.</summary>
    private sealed class RecordingEmailSender(bool succeeds) : IEmailReceiptSender
    {
        public Task<EmailSendResult> SendReceiptAsync(EmailReceiptRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult(succeeds
                ? new EmailSendResult(true, $"sim_email_{Guid.NewGuid():N}", null)
                : new EmailSendResult(false, null, "email provider down"));
    }

    /// <summary>No-op checkout session service for tests that don't exercise checkout.</summary>
    private sealed class NullCheckoutSessionService : ICheckoutSessionService
    {
        public Task<CheckoutSessionDto> CreateSessionAsync(
            CreateCheckoutSessionRequestDto request,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new CheckoutSessionDto
            {
                Id = Guid.NewGuid(),
                Token = $"test_token_{Guid.NewGuid():N}",
                PaymentIntentId = request.PaymentIntentId,
                CheckoutUrl = "/checkout/test"
            });

        public Task<CheckoutSessionDto?> ResolveSessionAsync(string token, CancellationToken cancellationToken = default) =>
            Task.FromResult<CheckoutSessionDto?>(null);

        public Task CompleteSessionAsync(string token, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    /// <summary>Intent service for tests that never reach intent creation.</summary>
    private sealed class UnusedIntentService : IPaymentIntentService
    {
        public Task<PagedResult<PaymentIntentSummaryDto>> ListIntentsAsync(PaymentIntentListQuery query, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<PaymentIntentDto> CreateIntentAsync(CreatePaymentIntentRequestDto request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<PaymentIntentDto?> GetIntentByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<ProcessPaymentResultDto> ProcessPaymentAsync(ProcessPaymentRequestDto request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<bool> HandleWebhookNotificationAsync(string providerCode, string rawBody, IHeaderDictionary headers, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<PaymentIntentDto> ConfirmPaymentStatusAsync(Guid id, string status, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<bool> ExpireIfUnpaidAsync(Guid id, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<PaymentIntentDto> SimulateSucceedAsync(Guid id, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
