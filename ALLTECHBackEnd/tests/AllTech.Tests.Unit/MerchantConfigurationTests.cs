using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using AllTech.Admin.Implementation.Interfaces;
using AllTech.Admin.Implementation.Services;
using AllTech.Admin.Infrastructure.DataContexts;
using AllTech.Admin.Infrastructure.Models;
using AllTech.Shared.Enums;
using AllTech.Shared.Exceptions;
using Xunit;

namespace AllTech.Tests.Unit;

public class MerchantConfigurationTests
{
    private static (AdminDbContext Db, IMemoryCache Cache) CreateContext()
    {
        var options = new DbContextOptionsBuilder<AdminDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        var db = new AdminDbContext(options);
        var cache = new MemoryCache(new MemoryCacheOptions());
        return (db, cache);
    }

    [Fact]
    public async Task SubmitSettingsAsync_ExceedsPlatformMaximum_ThrowsDomainException()
    {
        var (db, cache) = CreateContext();
        var service = new MerchantConfigurationService(db, cache);
        var merchantId = Guid.NewGuid();
        var actorId = Guid.NewGuid();

        var request = new SubmitMerchantSettingsRequest(
            MaxPerTransaction: 6_000_000.00m, // Platform max is 5,000,000
            DailyLimit: 10_000_000.00m,
            AllowedCurrencies: ["ETB"],
            EnabledPaymentMethods: ["telebirr"],
            FeePlanCode: "standard_merchant",
            EffectiveFromUtc: DateTime.UtcNow,
            Reason: "Test"
        );

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            service.SubmitSettingsAsync(merchantId, actorId, request));

        Assert.Equal("merchant_settings.exceeds_platform_max", ex.Code);
        Assert.Equal(400, ex.StatusCode);
    }

    [Fact]
    public async Task SubmitSettingsAsync_DailyLimitLessThanMaxPerTxn_ThrowsDomainException()
    {
        var (db, cache) = CreateContext();
        var service = new MerchantConfigurationService(db, cache);
        var merchantId = Guid.NewGuid();
        var actorId = Guid.NewGuid();

        var request = new SubmitMerchantSettingsRequest(
            MaxPerTransaction: 500_000.00m,
            DailyLimit: 200_000.00m, // Less than MaxPerTransaction
            AllowedCurrencies: ["ETB"],
            EnabledPaymentMethods: ["telebirr"],
            FeePlanCode: "standard_merchant",
            EffectiveFromUtc: DateTime.UtcNow,
            Reason: "Test"
        );

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            service.SubmitSettingsAsync(merchantId, actorId, request));

        Assert.Equal("merchant_settings.invalid_daily_limit", ex.Code);
        Assert.Equal(400, ex.StatusCode);
    }

    [Fact]
    public async Task SubmitSettingsAsync_UnsupportedCurrency_ThrowsDomainException()
    {
        var (db, cache) = CreateContext();
        var service = new MerchantConfigurationService(db, cache);
        var merchantId = Guid.NewGuid();
        var actorId = Guid.NewGuid();

        var request = new SubmitMerchantSettingsRequest(
            MaxPerTransaction: 50_000.00m,
            DailyLimit: 200_000.00m,
            AllowedCurrencies: ["XYZ"], // Unsupported
            EnabledPaymentMethods: ["telebirr"],
            FeePlanCode: "standard_merchant",
            EffectiveFromUtc: DateTime.UtcNow,
            Reason: "Test"
        );

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            service.SubmitSettingsAsync(merchantId, actorId, request));

        Assert.Equal("merchant_settings.unsupported_currency", ex.Code);
    }

    [Fact]
    public async Task SubmitSettingsAsync_UnsupportedPaymentMethod_ThrowsDomainException()
    {
        var (db, cache) = CreateContext();
        var service = new MerchantConfigurationService(db, cache);
        var merchantId = Guid.NewGuid();
        var actorId = Guid.NewGuid();

        var request = new SubmitMerchantSettingsRequest(
            MaxPerTransaction: 50_000.00m,
            DailyLimit: 200_000.00m,
            AllowedCurrencies: ["ETB"],
            EnabledPaymentMethods: ["crypto_bitcoin"], // Unsupported
            FeePlanCode: "standard_merchant",
            EffectiveFromUtc: DateTime.UtcNow,
            Reason: "Test"
        );

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            service.SubmitSettingsAsync(merchantId, actorId, request));

        Assert.Equal("merchant_settings.unsupported_payment_method", ex.Code);
    }

    [Fact]
    public async Task SubmitSettingsAsync_InvalidFeePlan_ThrowsDomainException()
    {
        var (db, cache) = CreateContext();
        var service = new MerchantConfigurationService(db, cache);
        var merchantId = Guid.NewGuid();
        var actorId = Guid.NewGuid();

        var request = new SubmitMerchantSettingsRequest(
            MaxPerTransaction: 50_000.00m,
            DailyLimit: 200_000.00m,
            AllowedCurrencies: ["ETB"],
            EnabledPaymentMethods: ["telebirr"],
            FeePlanCode: "invented_custom_fee_plan", // Invalid
            EffectiveFromUtc: DateTime.UtcNow,
            Reason: "Test"
        );

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            service.SubmitSettingsAsync(merchantId, actorId, request));

        Assert.Equal("merchant_settings.invalid_fee_plan", ex.Code);
    }

    [Fact]
    public async Task SubmitSettingsAsync_InitialConfiguration_ActivatesDirectly()
    {
        var (db, cache) = CreateContext();
        var service = new MerchantConfigurationService(db, cache);
        var merchantId = Guid.NewGuid();
        var actorId = Guid.NewGuid();

        var request = new SubmitMerchantSettingsRequest(
            MaxPerTransaction: 100_000.00m,
            DailyLimit: 500_000.00m,
            AllowedCurrencies: ["ETB", "USD"],
            EnabledPaymentMethods: ["telebirr", "cbebirr"],
            FeePlanCode: "standard_merchant",
            EffectiveFromUtc: DateTime.UtcNow,
            Reason: "Initial configuration"
        );

        var result = await service.SubmitSettingsAsync(merchantId, actorId, request);

        Assert.Equal("active", result.Status);
        Assert.Equal(1, result.Version);
        Assert.Equal(100_000.00m, result.MaxPerTransaction);
        Assert.Equal(500_000.00m, result.DailyLimit);
        Assert.Equal(actorId, result.CreatedBy);
        Assert.Equal(actorId, result.ApprovedBy);
    }

    [Fact]
    public async Task SubmitSettingsAsync_LimitIncrease_TriggersDualApproval_SetsPendingApproval()
    {
        var (db, cache) = CreateContext();
        var service = new MerchantConfigurationService(db, cache);
        var merchantId = Guid.NewGuid();
        var makerId = Guid.NewGuid();

        // 1. Initial active settings
        var initialRequest = new SubmitMerchantSettingsRequest(
            MaxPerTransaction: 100_000.00m,
            DailyLimit: 500_000.00m,
            AllowedCurrencies: ["ETB"],
            EnabledPaymentMethods: ["telebirr"],
            FeePlanCode: "standard_merchant",
            EffectiveFromUtc: DateTime.UtcNow,
            Reason: "Initial"
        );
        await service.SubmitSettingsAsync(merchantId, makerId, initialRequest);

        // 2. Limit increase submitted
        var increaseRequest = new SubmitMerchantSettingsRequest(
            MaxPerTransaction: 300_000.00m, // Increased from 100,000
            DailyLimit: 1_500_000.00m,     // Increased from 500,000
            AllowedCurrencies: ["ETB", "USD"],
            EnabledPaymentMethods: ["telebirr", "cbebirr"],
            FeePlanCode: "standard_merchant",
            EffectiveFromUtc: DateTime.UtcNow,
            Reason: "Higher business volume"
        );
        var pending = await service.SubmitSettingsAsync(merchantId, makerId, increaseRequest);

        // Assert pending status and versioning
        Assert.Equal("pending_approval", pending.Status);
        Assert.Equal(2, pending.Version);
        Assert.NotNull(pending.ApprovalRequestId);

        // Verify ApprovalRequest was created
        var approval = await db.ApprovalRequests.FirstOrDefaultAsync(a => a.Id == pending.ApprovalRequestId);
        Assert.NotNull(approval);
        Assert.Equal("merchant.settings.increase_limit", approval.ActionType);
        Assert.Equal("pending", approval.Status);
        Assert.Equal(makerId, approval.RequestedBy);

        // Verify active settings remain version 1 until approved
        var currentActive = await service.GetCurrentSettingsAsync(merchantId);
        Assert.NotNull(currentActive);
        Assert.Equal(1, currentActive.Version);
        Assert.Equal(100_000.00m, currentActive.MaxPerTransaction);
    }

    [Fact]
    public async Task ApproveSettingsAsync_SameUserSelfApproval_ThrowsForbidden()
    {
        var (db, cache) = CreateContext();
        var service = new MerchantConfigurationService(db, cache);
        var merchantId = Guid.NewGuid();
        var makerId = Guid.NewGuid();

        await service.SubmitSettingsAsync(merchantId, makerId, new(100_000m, 500_000m, ["ETB"], ["telebirr"], "standard_merchant", DateTime.UtcNow, "initial"));
        var pending = await service.SubmitSettingsAsync(merchantId, makerId, new(200_000m, 800_000m, ["ETB"], ["telebirr"], "standard_merchant", DateTime.UtcNow, "increase"));

        // Maker attempts self-approval
        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            service.ApproveSettingsAsync(merchantId, pending.Id, makerId, "I approve my own request"));

        Assert.Equal(403, ex.StatusCode);
        Assert.Equal("approval.self_approval_forbidden", ex.Code);
    }

    [Fact]
    public async Task ApproveSettingsAsync_SecondAdministrator_ActivatesAndRetiresOld()
    {
        var (db, cache) = CreateContext();
        var service = new MerchantConfigurationService(db, cache);
        var merchantId = Guid.NewGuid();
        var makerId = Guid.NewGuid();
        var checkerId = Guid.NewGuid();

        await service.SubmitSettingsAsync(merchantId, makerId, new(100_000m, 500_000m, ["ETB"], ["telebirr"], "standard_merchant", DateTime.UtcNow, "v1"));
        var pending = await service.SubmitSettingsAsync(merchantId, makerId, new(250_000m, 1_000_000m, ["ETB", "USD"], ["telebirr", "cbebirr"], "high_volume_merchant", DateTime.UtcNow, "v2 increase"));

        // Checker approves
        var approved = await service.ApproveSettingsAsync(merchantId, pending.Id, checkerId, "Approved after financial review");

        Assert.Equal("active", approved.Status);
        Assert.Equal(checkerId, approved.ApprovedBy);
        Assert.NotNull(approved.ApprovedAtUtc);

        // Verify version 1 is retired
        var allVersions = await service.GetSettingsVersionsAsync(merchantId);
        var v1 = allVersions.FirstOrDefault(v => v.Version == 1);
        Assert.NotNull(v1);
        Assert.Equal("retired", v1.Status);

        // Verify currently active settings is version 2
        var active = await service.GetCurrentSettingsAsync(merchantId);
        Assert.NotNull(active);
        Assert.Equal(2, active.Version);
        Assert.Equal(250_000m, active.MaxPerTransaction);
    }

    [Fact]
    public async Task DocumentTypeService_DeactivateAsync_SetsIsActiveFalse()
    {
        var (db, _) = CreateContext();
        var docService = new DocumentTypeService(db);

        var created = await docService.CreateAsync(new CreateDocumentTypeRequest(
            DocumentCategory: DocumentCategory.KybVerification,
            Name: "Tax Clearance",
            Module: "merchant",
            AllowedExtensions: ["pdf"],
            AllowedMimeTypes: ["application/pdf"],
            MaxFileSizeBytes: 10 * 1024 * 1024,
            Description: "Tax clearance certificate",
            IsActive: true,
            IsRequired: true
        ));

        Assert.True(created.IsActive);
        Assert.True(created.IsRequired);

        // Deactivate
        var deactivated = await docService.DeactivateAsync(created.Id);

        Assert.False(deactivated.IsActive);
        Assert.True(deactivated.IsRequired); // Preserved

        var fetched = await docService.GetAsync(created.Id);
        Assert.False(fetched.IsActive);
    }

    [Fact]
    public async Task DocumentTypeService_CreateAsync_InfersMimeTypesWhenOmitted()
    {
        var (db, _) = CreateContext();
        var docService = new DocumentTypeService(db);

        var created = await docService.CreateAsync(new CreateDocumentTypeRequest(
            DocumentCategory: DocumentCategory.KybVerification,
            Name: "Bank Confirmation Letter",
            Module: "merchant",
            AllowedExtensions: ["pdf", "jpg", "png"],
            AllowedMimeTypes: null,
            MaxFileSizeBytes: 5 * 1024 * 1024,
            Description: "Bank confirmation letter"
        ));

        Assert.Contains("application/pdf", created.AllowedMimeTypes);
        Assert.Contains("image/jpeg", created.AllowedMimeTypes);
        Assert.Contains("image/png", created.AllowedMimeTypes);
    }

    [Fact]
    public async Task GetMerchantDocumentRequirementsAsync_ReturnsRequiredAndOptionalStatus()
    {
        var (db, cache) = CreateContext();
        var docService = new DocumentTypeService(db);
        var configService = new MerchantConfigurationService(db, cache);

        await docService.CreateAsync(new(
            DocumentCategory: DocumentCategory.KybVerification,
            Name: "Trade License",
            Module: "merchant",
            AllowedExtensions: ["pdf", "jpg"],
            AllowedMimeTypes: ["application/pdf", "image/jpeg"],
            MaxFileSizeBytes: 5 * 1024 * 1024,
            Description: "Required business license",
            IsActive: true,
            IsRequired: true
        ));

        await docService.CreateAsync(new(
            DocumentCategory: DocumentCategory.KybVerification,
            Name: "Utility Bill",
            Module: "merchant",
            AllowedExtensions: ["pdf"],
            AllowedMimeTypes: ["application/pdf"],
            MaxFileSizeBytes: 5 * 1024 * 1024,
            Description: "Optional proof of address",
            IsActive: true,
            IsRequired: false
        ));

        var reqs = await configService.GetMerchantDocumentRequirementsAsync(Guid.NewGuid());

        var reqDoc = reqs.FirstOrDefault(r => r.Name == "Trade License");
        Assert.NotNull(reqDoc);
        Assert.True(reqDoc.IsRequired);
        Assert.Contains("pdf", reqDoc.AllowedExtensions);
        Assert.Contains("jpg", reqDoc.AllowedExtensions);

        var optDoc = reqs.FirstOrDefault(r => r.Name == "Utility Bill");
        Assert.NotNull(optDoc);
        Assert.False(optDoc.IsRequired);
    }

    [Fact]
    public async Task DocumentTypeService_CreateAsync_ThrowsOnEmptyRequiredFields()
    {
        var (db, _) = CreateContext();
        var docService = new DocumentTypeService(db);

        // Missing category
        var ex1 = await Assert.ThrowsAsync<DomainException>(() => docService.CreateAsync(new(
            DocumentCategory: null,
            Name: "Valid Name",
            Module: "merchant",
            AllowedExtensions: ["pdf"],
            AllowedMimeTypes: null,
            MaxFileSizeBytes: 1024 * 1024,
            Description: null
        )));
        Assert.Equal("document_type.category_required", ex1.Code);

        // Empty name
        var ex2 = await Assert.ThrowsAsync<DomainException>(() => docService.CreateAsync(new(
            DocumentCategory: DocumentCategory.KybVerification,
            Name: "",
            Module: "merchant",
            AllowedExtensions: ["pdf"],
            AllowedMimeTypes: null,
            MaxFileSizeBytes: 1024 * 1024,
            Description: null
        )));
        Assert.Equal("document_type.name_required", ex2.Code);

        // Empty module
        var ex3 = await Assert.ThrowsAsync<DomainException>(() => docService.CreateAsync(new(
            DocumentCategory: DocumentCategory.KybVerification,
            Name: "Valid Name",
            Module: "",
            AllowedExtensions: ["pdf"],
            AllowedMimeTypes: null,
            MaxFileSizeBytes: 1024 * 1024,
            Description: null
        )));
        Assert.Equal("document_type.module_required", ex3.Code);

        // Zero / negative size
        var ex4 = await Assert.ThrowsAsync<DomainException>(() => docService.CreateAsync(new(
            DocumentCategory: DocumentCategory.KybVerification,
            Name: "Valid Name",
            Module: "merchant",
            AllowedExtensions: ["pdf"],
            AllowedMimeTypes: null,
            MaxFileSizeBytes: 0,
            Description: null
        )));
        Assert.Equal("document_type.invalid_max_file_size", ex4.Code);

        // Empty extensions
        var ex5 = await Assert.ThrowsAsync<DomainException>(() => docService.CreateAsync(new(
            DocumentCategory: DocumentCategory.KybVerification,
            Name: "Valid Name",
            Module: "merchant",
            AllowedExtensions: [],
            AllowedMimeTypes: null,
            MaxFileSizeBytes: 1024 * 1024,
            Description: null
        )));
        Assert.Equal("document_type.invalid_allowed_extensions", ex5.Code);

        // Unsupported extension throws
        var ex6 = await Assert.ThrowsAsync<DomainException>(() => docService.CreateAsync(new(
            DocumentCategory: DocumentCategory.KybVerification,
            Name: "Valid Name 2",
            Module: "merchant",
            AllowedExtensions: ["exe", "pdf"],
            AllowedMimeTypes: null,
            MaxFileSizeBytes: 1024 * 1024,
            Description: null
        )));
        Assert.Equal("document_type.invalid_allowed_extensions", ex6.Code);
        Assert.Contains("File extension 'exe' is not supported", ex6.Message);
    }

    [Fact]
    public async Task DocumentTypeService_CreateAsync_ThrowsWhenDuplicateCodeExists()
    {
        var (db, _) = CreateContext();
        var docService = new DocumentTypeService(db);

        await docService.CreateAsync(new(
            Name: "Commercial Registration",
            Module: "merchant",
            DocumentCategory: DocumentCategory.KybVerification,
            AllowedExtensions: ["pdf"],
            AllowedMimeTypes: ["application/pdf"],
            MaxFileSizeBytes: 5 * 1024 * 1024,
            Description: null
        ));

        var ex = await Assert.ThrowsAsync<DomainException>(() => docService.CreateAsync(new(
            Name: "Commercial Registration",
            Module: "merchant",
            DocumentCategory: DocumentCategory.KybVerification,
            AllowedExtensions: ["pdf"],
            AllowedMimeTypes: ["application/pdf"],
            MaxFileSizeBytes: 5 * 1024 * 1024,
            Description: null
        )));

        Assert.Equal("document_type.name_exists", ex.Code);
        Assert.Equal(400, ex.StatusCode);
    }

    [Fact]
    public void MerchantPermissionsCipher_EncryptAndDecrypt_RoundTripsSuccessfully()
    {
        var userId = Guid.NewGuid();
        var perms = new List<string> { "merchant.dashboard.view", "merchant.transactions.view", "merchant.users.manage" };
        var encrypted = AllTech.Merchants.Implementation.Services.MerchantPermissionsCipher.Encrypt(perms, userId);

        Assert.NotNull(encrypted);
        Assert.DoesNotContain("merchant.dashboard.view", encrypted);

        var decrypted = AllTech.Merchants.Implementation.Services.MerchantPermissionsCipher.Decrypt(encrypted, userId);
        Assert.Equal(perms.Count, decrypted.Count);
        Assert.Contains("merchant.dashboard.view", decrypted);
        Assert.Contains("merchant.transactions.view", decrypted);
        Assert.Contains("merchant.users.manage", decrypted);
    }
}
