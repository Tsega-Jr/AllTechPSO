using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using AllTech.Merchants.Implementation.DTOs;
using AllTech.Merchants.Implementation.HttpClients;
using AllTech.Merchants.Implementation.Interfaces;
using AllTech.Merchants.Implementation.Services;
using AllTech.Merchants.Infrastructure.DataContexts;
using AllTech.Merchants.Infrastructure.Enums;
using AllTech.Merchants.Infrastructure.Models;
using AllTech.Merchants.Infrastructure.Storage;
using AllTech.Shared.Enums;
using AllTech.Shared.Exceptions;
using AllTech.Shared.Options;
using Xunit;

namespace AllTech.Tests.Unit;

public class MerchantMissingEndpointsTests
{
    private static MerchantDbContext CreateInMemoryDbContext()
    {
        var options = new DbContextOptionsBuilder<MerchantDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        return new MerchantDbContext(options);
    }

    private class FakeFileStorageService : IFileStorageService
    {
        public Task<string> SaveAsync(string subDirectory, string fileName, Stream contentStream, CancellationToken cancellationToken = default)
            => Task.FromResult($"test/{fileName}");

        public Task<string?> MoveAsync(string sourceStorageRef, string targetSubDirectory, string targetFileName, CancellationToken cancellationToken = default)
            => Task.FromResult<string?>($"test/{targetFileName}");

        public Task<(Stream Stream, string ContentType)?> OpenReadAsync(string storageRef, CancellationToken cancellationToken = default)
            => Task.FromResult<(Stream Stream, string ContentType)?>(null);

        public Task<bool> DeleteAsync(string storageRef, CancellationToken cancellationToken = default)
            => Task.FromResult(true);

        public bool Exists(string storageRef) => true;
    }

    private class FakeIdentityApiClient : IIdentityApiClient
    {
        public Task<IdentityUserResultDto> RegisterMerchantUserAsync(string phone, string? email, string fullName, string password, string? role = null, CancellationToken ct = default)
            => Task.FromResult(new IdentityUserResultDto(Guid.NewGuid(), phone, email, fullName, "Active"));

        public Task UpdateMerchantUserRoleAsync(Guid userId, string role, CancellationToken ct = default)
            => Task.CompletedTask;

        public Task<IReadOnlyList<IdentityRoleDto>> GetRolesAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<IdentityRoleDto>>([]);

        public Task AssignUserRolesAsync(Guid userId, IReadOnlyList<Guid> roleIds, CancellationToken ct = default)
            => Task.CompletedTask;
    }

    private static (MerchantAdminService AdminService, MerchantService Service, MerchantDbContext Db) CreateServices()
    {
        var db = CreateInMemoryDbContext();
        var storage = new FakeFileStorageService();
        var identity = new FakeIdentityApiClient();
        var jwtOptions = Options.Create(new JwtOptions { TokenSecret = "test_signing_secret_for_tests_only_32_chars_min" });

        var docService = new MerchantDocumentService(db, storage);
        var adminService = new MerchantAdminService(db, docService, storage, jwtOptions);
        var merchantService = new MerchantService(db, identity, storage);

        return (adminService, merchantService, db);
    }

    // ==========================================
    // Phase 2 A: Merchant Users (Staff view)
    // ==========================================
    [Fact]
    public async Task GetMerchantUsersAsync_NonexistentMerchant_ThrowsDomainException404()
    {
        var (adminService, _, _) = CreateServices();
        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            adminService.GetMerchantUsersAsync(Guid.NewGuid()));

        Assert.Equal(404, ex.StatusCode);
        Assert.Equal("merchant.not_found", ex.Code);
    }

    [Fact]
    public async Task GetMerchantUsersAsync_ExistingMerchant_ReturnsUsersWithMaskedCredentials()
    {
        var (adminService, _, db) = CreateServices();
        var merchantId = Guid.NewGuid();

        var merchant = new Merchant
        {
            Id = merchantId,
            Name = "Habesha Coffee",
            Status = MerchantStatus.Active
        };
        db.Merchants.Add(merchant);

        var user = new MerchantUser
        {
            Id = Guid.NewGuid(),
            MerchantId = merchantId,
            FullName = "Almaz Ayana",
            Email = "almaz.ayana@habeshacoffee.com",
            Phone = "+251911223344",
            Role = MerchantUserRole.Owner,
            Status = MerchantUserStatus.Active
        };
        db.MerchantUsers.Add(user);
        await db.SaveChangesAsync();

        var result = await adminService.GetMerchantUsersAsync(merchantId);

        Assert.NotNull(result);
        Assert.Single(result);
        var u = result[0];
        Assert.Equal(user.Id, u.Id);
        Assert.Equal(merchantId, u.MerchantId);
        Assert.Equal("Almaz Ayana", u.FullName);
        Assert.Equal("Owner", u.Role);
        Assert.Equal("Active", u.Status);
        Assert.Contains("***", u.MaskedEmail);
        Assert.DoesNotContain("almaz.ayana@", u.MaskedEmail);
        Assert.Contains("***", u.MaskedPhone);
    }

    // ==========================================
    // Phase 2 B: Merchant History
    // ==========================================
    [Fact]
    public async Task GetMerchantHistoryAsync_NonexistentMerchant_ThrowsDomainException404()
    {
        var (_, service, _) = CreateServices();
        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            service.GetMerchantHistoryAsync(Guid.NewGuid()));

        Assert.Equal(404, ex.StatusCode);
        Assert.Equal("merchant.not_found", ex.Code);
    }

    [Fact]
    public async Task GetMerchantHistoryAsync_ExistingMerchant_ReturnsChronologicalAuditTrail()
    {
        var (_, service, db) = CreateServices();
        var merchantId = Guid.NewGuid();

        db.Merchants.Add(new Merchant
        {
            Id = merchantId,
            Name = "Entoto Tech",
            Status = MerchantStatus.Active
        });

        db.MerchantAuditLogs.Add(new MerchantAuditLog
        {
            Id = Guid.NewGuid(),
            MerchantId = merchantId,
            ActionType = "MerchantApplicationApproved",
            ActorEmail = "staff@alltech.et",
            Reason = "KYB verified successfully",
            CreatedAtUtc = DateTime.UtcNow.AddHours(-2)
        });

        db.MerchantStatusHistories.Add(new MerchantStatusHistory
        {
            Id = Guid.NewGuid(),
            MerchantId = merchantId,
            OldStatus = "Submitted",
            NewStatus = "Active",
            Reason = "Approved by staff",
            CreatedAtUtc = DateTime.UtcNow.AddHours(-1)
        });

        await db.SaveChangesAsync();

        var history = await service.GetMerchantHistoryAsync(merchantId);

        Assert.NotNull(history);
        Assert.True(history.Count >= 2);
        // Verify sorted descending by date
        Assert.True(history[0].AtUtc >= history[1].AtUtc);
    }

    // ==========================================
    // Phase 2 C: Merchant Integration
    // ==========================================
    [Fact]
    public async Task GetMerchantIntegrationAsync_NonexistentMerchant_ThrowsDomainException404()
    {
        var (_, service, _) = CreateServices();
        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            service.GetMerchantIntegrationAsync(Guid.NewGuid()));

        Assert.Equal(404, ex.StatusCode);
        Assert.Equal("merchant.not_found", ex.Code);
    }

    [Fact]
    public async Task GetMerchantIntegrationAsync_NoIntegration_ReturnsEmptyKeysAndNullWebhook()
    {
        var (_, service, db) = CreateServices();
        var merchantId = Guid.NewGuid();

        db.Merchants.Add(new Merchant
        {
            Id = merchantId,
            Name = "Solo Merchant",
            Status = MerchantStatus.Active
        });
        await db.SaveChangesAsync();

        var result = await service.GetMerchantIntegrationAsync(merchantId);

        Assert.NotNull(result);
        Assert.Empty(result.Keys);
        Assert.Null(result.Webhook);
    }

    [Fact]
    public async Task GetMerchantIntegrationAsync_WithIntegration_ReturnsMaskedSecretNeverRaw()
    {
        var (_, service, db) = CreateServices();
        var merchantId = Guid.NewGuid();

        db.Merchants.Add(new Merchant
        {
            Id = merchantId,
            Name = "Tech Mart PLC",
            Status = MerchantStatus.Active
        });

        db.MerchantIntegrations.Add(new MerchantIntegration
        {
            Id = Guid.NewGuid(),
            MerchantId = merchantId,
            WebhookUrl = "https://techmart.et/webhook",
            Status = MerchantIntegrationStatus.Active,
            IsLive = true
        });
        await db.SaveChangesAsync();

        var result = await service.GetMerchantIntegrationAsync(merchantId);

        Assert.NotNull(result);
        Assert.NotEmpty(result.Keys);
        var secretKey = result.Keys.FirstOrDefault(k => k.Kind == "secret");
        Assert.NotNull(secretKey);
        Assert.Contains("****", secretKey.Value);
        Assert.NotNull(result.Webhook);
        Assert.Equal("https://techmart.et/webhook", result.Webhook.Url);
    }

    // ==========================================
    // Phase 2 D: Merchant Risk Flags
    // ==========================================
    [Fact]
    public async Task GetMerchantRiskFlagsAsync_NonexistentMerchant_ThrowsDomainException404()
    {
        var (_, service, _) = CreateServices();
        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            service.GetMerchantRiskFlagsAsync(Guid.NewGuid()));

        Assert.Equal(404, ex.StatusCode);
        Assert.Equal("merchant.not_found", ex.Code);
    }

    [Fact]
    public async Task GetMerchantRiskFlagsAsync_DerivesFlagsFromActualKybAndComplianceData()
    {
        var (_, service, db) = CreateServices();
        var merchantId = Guid.NewGuid();

        var merchant = new Merchant
        {
            Id = merchantId,
            Name = "Risky Ventures",
            Status = MerchantStatus.Restricted,
            RiskTier = MerchantRiskTier.High
        };
        db.Merchants.Add(merchant);

        // Add PEP beneficial owner
        db.BeneficialOwners.Add(new BeneficialOwner
        {
            Id = Guid.NewGuid(),
            MerchantId = merchantId,
            FullName = "High Profile Individual",
            IsPep = true
        });

        // Add rejected document
        db.MerchantDocuments.Add(new MerchantDocument
        {
            Id = Guid.NewGuid(),
            MerchantId = merchantId,
            DocumentType = "BusinessLicense",
            FileName = "license.pdf",
            Status = MerchantDocumentStatus.Rejected
        });

        // Add settlement account on hold
        db.SettlementAccounts.Add(new SettlementAccount
        {
            Id = Guid.NewGuid(),
            MerchantId = merchantId,
            ProviderCode = "CBE",
            AccountNumber = "100012345678",
            AccountHolderName = "Risky Ventures",
            VerificationHoldExpiresAtUtc = DateTime.UtcNow.AddHours(12)
        });

        await db.SaveChangesAsync();

        var flags = await service.GetMerchantRiskFlagsAsync(merchantId);

        Assert.NotNull(flags);
        Assert.Contains(flags, f => f.Code == "pep" && f.Severity == "warning");
        Assert.Contains(flags, f => f.Code == "document_rejected" && f.Severity == "warning");
        Assert.Contains(flags, f => f.Code == "high_risk_tier" && f.Severity == "warning");
        Assert.Contains(flags, f => f.Code == "account_restricted" && f.Severity == "warning");
        Assert.Contains(flags, f => f.Code == "settlement_hold" && f.Severity == "warning");
    }

    // ==========================================
    // Phase 2 E: Merchant Lifecycle Actions
    // ==========================================
    [Fact]
    public async Task SuspendMerchantAsync_ActiveMerchant_TransitionsToSuspendedAndAudits()
    {
        var (adminService, _, db) = CreateServices();
        var merchantId = Guid.NewGuid();

        db.Merchants.Add(new Merchant
        {
            Id = merchantId,
            Name = "Standard Merchant",
            Status = MerchantStatus.Active
        });
        await db.SaveChangesAsync();

        var decision = await adminService.SuspendMerchantAsync(
            merchantId,
            new AdminReviewDecisionRequest("Suspected fraudulent activity"),
            Guid.NewGuid(),
            "compliance@alltech.et",
            "127.0.0.1");

        Assert.Equal(MerchantStatus.Active, decision.OldStatus);
        Assert.Equal(MerchantStatus.Suspended, decision.NewStatus);

        var merchant = await db.Merchants.FirstAsync(m => m.Id == merchantId);
        Assert.Equal(MerchantStatus.Suspended, merchant.Status);
        Assert.NotNull(merchant.SuspendedAtUtc);

        var audit = await db.MerchantAuditLogs.FirstOrDefaultAsync(a => a.MerchantId == merchantId && a.ActionType == "MerchantSuspended");
        Assert.NotNull(audit);
        Assert.Equal("MerchantSuspended", audit.ActionType);
    }

    [Fact]
    public async Task SuspendMerchantAsync_AlreadySuspended_ThrowsInvalidTransition()
    {
        var (adminService, _, db) = CreateServices();
        var merchantId = Guid.NewGuid();

        db.Merchants.Add(new Merchant
        {
            Id = merchantId,
            Name = "Already Suspended Merchant",
            Status = MerchantStatus.Suspended
        });
        await db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            adminService.SuspendMerchantAsync(merchantId, null, Guid.NewGuid(), "staff@alltech.et", null));

        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("merchant.invalid_transition", ex.Code);
    }

    [Fact]
    public async Task ReinstateMerchantAsync_SuspendedMerchant_ReinstatesToActiveAndClearsSuspendedAt()
    {
        var (adminService, _, db) = CreateServices();
        var merchantId = Guid.NewGuid();

        db.Merchants.Add(new Merchant
        {
            Id = merchantId,
            Name = "Reinstatable Merchant",
            Status = MerchantStatus.Suspended,
            SuspendedAtUtc = DateTime.UtcNow.AddDays(-3)
        });
        await db.SaveChangesAsync();

        var decision = await adminService.ReinstateMerchantAsync(
            merchantId,
            new AdminReviewDecisionRequest("Investigation cleared, reinstated"),
            Guid.NewGuid(),
            "compliance@alltech.et",
            "127.0.0.1");

        Assert.Equal(MerchantStatus.Suspended, decision.OldStatus);
        Assert.Equal(MerchantStatus.Active, decision.NewStatus);

        var merchant = await db.Merchants.FirstAsync(m => m.Id == merchantId);
        Assert.Equal(MerchantStatus.Active, merchant.Status);
        Assert.Null(merchant.SuspendedAtUtc);
    }

    [Fact]
    public async Task RestrictMerchantAsync_ActiveMerchant_TransitionsToRestricted()
    {
        var (adminService, _, db) = CreateServices();
        var merchantId = Guid.NewGuid();

        db.Merchants.Add(new Merchant
        {
            Id = merchantId,
            Name = "Active Merchant",
            Status = MerchantStatus.Active
        });
        await db.SaveChangesAsync();

        var decision = await adminService.RestrictMerchantAsync(
            merchantId,
            new AdminReviewDecisionRequest("Under velocity investigation"),
            Guid.NewGuid(),
            "risk@alltech.et",
            "127.0.0.1");

        Assert.Equal(MerchantStatus.Active, decision.OldStatus);
        Assert.Equal(MerchantStatus.Restricted, decision.NewStatus);
    }

    [Fact]
    public async Task CloseMerchantAsync_AnyStatus_PermanentlyClosesMerchant()
    {
        var (adminService, _, db) = CreateServices();
        var merchantId = Guid.NewGuid();

        db.Merchants.Add(new Merchant
        {
            Id = merchantId,
            Name = "Closing Merchant",
            Status = MerchantStatus.Active
        });
        await db.SaveChangesAsync();

        var decision = await adminService.CloseMerchantAsync(
            merchantId,
            new AdminReviewDecisionRequest("Business ceased operations"),
            Guid.NewGuid(),
            "admin@alltech.et",
            "127.0.0.1");

        Assert.Equal(MerchantStatus.Closed, decision.NewStatus);
        var merchant = await db.Merchants.FirstAsync(m => m.Id == merchantId);
        Assert.NotNull(merchant.ClosedAtUtc);

        // Attempting to close again throws invalid_transition
        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            adminService.CloseMerchantAsync(merchantId, null, Guid.NewGuid(), "admin@alltech.et", null));
        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("merchant.invalid_transition", ex.Code);
    }

    // ==========================================
    // Phase 3: Internal Contracts
    // ==========================================
    [Fact]
    public async Task GetInternalMetricsAsync_CalculatesLiveMetricsFromDatabase()
    {
        var (adminService, _, db) = CreateServices();

        db.Merchants.AddRange(
            new Merchant { Id = Guid.NewGuid(), Name = "M1", Status = MerchantStatus.Active },
            new Merchant { Id = Guid.NewGuid(), Name = "M2", Status = MerchantStatus.Approved },
            new Merchant { Id = Guid.NewGuid(), Name = "M3", Status = MerchantStatus.UnderReview },
            new Merchant { Id = Guid.NewGuid(), Name = "M4", Status = MerchantStatus.Submitted },
            new Merchant { Id = Guid.NewGuid(), Name = "M5", Status = MerchantStatus.Suspended }
        );
        await db.SaveChangesAsync();

        var metrics = await adminService.GetInternalMetricsAsync();

        Assert.NotNull(metrics);
        Assert.Equal("database", metrics.Source);
        Assert.Equal(2, metrics.ActiveMerchants); // M1 + M2
        Assert.Equal(2, metrics.PendingReviews);   // M3 + M4
        Assert.True(metrics.PendingApprovals >= 2);
    }

    [Fact]
    public async Task UpdateStatusInternalAsync_ExecutesSuspendWorkflowAndReturnsOwnerVersion()
    {
        var (adminService, _, db) = CreateServices();
        var merchantId = Guid.NewGuid();

        db.Merchants.Add(new Merchant
        {
            Id = merchantId,
            Name = "Outbox Target",
            Status = MerchantStatus.Active
        });
        await db.SaveChangesAsync();

        var request = new InternalUpdateMerchantStatusRequest(
            Status: "Suspended",
            Action: "merchant.suspend",
            Reason: "Dual approval executed",
            ChangedBy: Guid.NewGuid(),
            ReviewerEmail: "admin@alltech.et");

        var result = await adminService.UpdateStatusInternalAsync(merchantId, request);

        Assert.NotNull(result);
        Assert.Equal("Suspended", result.Status);
        Assert.False(string.IsNullOrWhiteSpace(result.OwnerVersion));

        var merchant = await db.Merchants.FirstAsync(m => m.Id == merchantId);
        Assert.Equal(MerchantStatus.Suspended, merchant.Status);
    }

    [Fact]
    public async Task UpdateSettingsInternalAsync_ValidatesLimitsAndPersistsInLimitsTable()
    {
        var (adminService, _, db) = CreateServices();
        var merchantId = Guid.NewGuid();

        db.Merchants.Add(new Merchant
        {
            Id = merchantId,
            Name = "Growing Merchant",
            Status = MerchantStatus.Active
        });
        await db.SaveChangesAsync();

        // Exceeds platform ceiling should throw
        var invalidReq = new InternalUpdateMerchantSettingsRequest(
            MerchantId: merchantId,
            Version: 2,
            MaxPerTransaction: 6_000_000m, // Platform max 5M
            DailyLimit: 10_000_000m,
            AllowedCurrencies: ["ETB"],
            EnabledPaymentMethods: ["telebirr"],
            FeePlanCode: "standard_merchant",
            FeePlanName: "Standard",
            EffectiveFromUtc: DateTime.UtcNow,
            Reason: "Limit increase");

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            adminService.UpdateSettingsInternalAsync(merchantId, invalidReq));
        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("merchant_settings.exceeds_platform_max", ex.Code);

        // Valid limit should succeed and persist
        var validReq = new InternalUpdateMerchantSettingsRequest(
            MerchantId: merchantId,
            Version: 2,
            MaxPerTransaction: 200_000m,
            DailyLimit: 1_000_000m,
            AllowedCurrencies: ["ETB"],
            EnabledPaymentMethods: ["telebirr", "cbebirr"],
            FeePlanCode: "standard_merchant",
            FeePlanName: "Standard",
            EffectiveFromUtc: DateTime.UtcNow,
            Reason: "Approved tier bump");

        var result = await adminService.UpdateSettingsInternalAsync(merchantId, validReq);
        Assert.NotNull(result);
        Assert.Equal("applied", result.Status);
        Assert.False(string.IsNullOrWhiteSpace(result.OwnerVersion));

        var limits = await db.MerchantLimits.Where(l => l.MerchantId == merchantId).ToListAsync();
        Assert.Equal(2, limits.Count); // PerTxn and Daily
        var perTxn = limits.First(l => l.LimitType == MerchantLimitType.PerTxn);
        Assert.Equal(200_000L * 100, perTxn.Amount);
    }

    [Fact]
    public async Task ChangeSettlementAccountInternalAsync_ValidatesAndEnforcesVerificationHold()
    {
        var (adminService, _, db) = CreateServices();
        var merchantId = Guid.NewGuid();

        db.Merchants.Add(new Merchant
        {
            Id = merchantId,
            Name = "Settling Merchant",
            Status = MerchantStatus.Active,
            SettlementCurrency = "ETB"
        });
        await db.SaveChangesAsync();

        // Invalid account number throws
        var invalidReq = new InternalChangeSettlementAccountRequest(
            ProviderCode: "CBE",
            AccountNumber: "ABC", // Letters invalid
            AccountHolderName: "Settling Merchant",
            Currency: "ETB",
            Reason: "Dual approval change",
            ChangedByUserId: Guid.NewGuid());

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            adminService.ChangeSettlementAccountInternalAsync(merchantId, invalidReq));
        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("settlement_account.account_number_invalid", ex.Code);

        // Account holder with digits throws
        var invalidHolderReq = new InternalChangeSettlementAccountRequest(
            ProviderCode: "CBE",
            AccountNumber: "1000 2345 6789",
            AccountHolderName: "Merchant 123", // Numbers invalid
            Currency: "ETB",
            Reason: "Dual approval change",
            ChangedByUserId: Guid.NewGuid());

        var exHolder = await Assert.ThrowsAsync<DomainException>(() =>
            adminService.ChangeSettlementAccountInternalAsync(merchantId, invalidHolderReq));
        Assert.Equal(400, exHolder.StatusCode);
        Assert.Equal("settlement_account.account_holder_invalid", exHolder.Code);

        // Valid account number succeeds with 24-hr hold
        var validReq = new InternalChangeSettlementAccountRequest(
            ProviderCode: "CBE",
            AccountNumber: "1000 2345 6789",
            AccountHolderName: "Settling Merchant PLC",
            Currency: "ETB",
            Reason: "Dual approval change",
            ChangedByUserId: Guid.NewGuid());

        var result = await adminService.ChangeSettlementAccountInternalAsync(merchantId, validReq);
        Assert.NotNull(result);
        Assert.Equal("applied", result.Status);
        Assert.False(string.IsNullOrWhiteSpace(result.OwnerVersion));

        var account = await db.SettlementAccounts.FirstAsync(a => a.MerchantId == merchantId);
        Assert.Equal("CBE", account.ProviderCode);
        Assert.Equal("1000 2345 6789", account.AccountNumber);
        Assert.Equal(SettlementAccountStatus.PendingVerification, account.Status);
        Assert.NotNull(account.VerificationHoldExpiresAtUtc);
        Assert.True(account.VerificationHoldExpiresAtUtc > DateTime.UtcNow.AddHours(23));
    }
}
