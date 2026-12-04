



using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using AllTech.Merchants.Implementation.DTOs;
using AllTech.Merchants.Implementation.Services;
using AllTech.Merchants.Infrastructure.DataContexts;
using AllTech.Merchants.Infrastructure.Enums;
using AllTech.Merchants.Infrastructure.Models;
using AllTech.Merchants.Infrastructure.Storage;
using AllTech.Shared.Enums;
using AllTech.Shared.Exceptions;
using AllTech.Shared.Options;

namespace AllTech.Tests.Unit;

public class MerchantDocumentRejectionTests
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

    private static (MerchantAdminService AdminService, MerchantDbContext Db) CreateServices()
    {
        var db = CreateInMemoryDbContext();
        var storage = new FakeFileStorageService();
        var jwtOptions = Options.Create(new JwtOptions { TokenSecret = "test_signing_secret_for_tests_only_32_chars_min" });
        var docService = new MerchantDocumentService(db, storage);
        var adminService = new MerchantAdminService(db, docService, storage, jwtOptions);
        return (adminService, db);
    }

    [Fact]
    public async Task RejectDocument_WhenRequiredDocument_RevertsMerchantAndAppStatusToUnderReview()
    {
        var (adminService, db) = CreateServices();
        var merchantId = Guid.NewGuid();
        var appId = Guid.NewGuid();
        var docId = Guid.NewGuid();

        var merchant = new Merchant
        {
            Id = merchantId,
            Name = "Active Merchant Ltd",
            Status = MerchantStatus.Active
        };
        var app = new MerchantApplication
        {
            Id = appId,
            MerchantId = merchantId,
            Status = MerchantApplicationStatus.Approved
        };
        var doc = new MerchantDocument
        {
            Id = docId,
            MerchantId = merchantId,
            ApplicationId = appId,
            DocumentType = MerchantDocumentTypes.BusinessLicense, // Mandatory/Required
            FileName = "license.pdf",
            StorageRef = "test/license.pdf",
            Status = MerchantDocumentStatus.Pending
        };

        db.Merchants.Add(merchant);
        db.MerchantApplications.Add(app);
        db.MerchantDocuments.Add(doc);
        await db.SaveChangesAsync();

        var result = await adminService.VerifyDocumentAsync(
            merchantId,
            docId,
            new AdminVerifyDocumentRequest(DocumentVerificationVerdict.Rejected, "License expired"),
            Guid.NewGuid(),
            "admin@alltech.et",
            "127.0.0.1");

        Assert.Equal(MerchantDocumentStatus.Rejected, result.Status);

        var updatedMerchant = await db.Merchants.FindAsync(merchantId);
        Assert.NotNull(updatedMerchant);
        Assert.Equal(MerchantStatus.UnderReview, updatedMerchant.Status);

        var updatedApp = await db.MerchantApplications.FindAsync(appId);
        Assert.NotNull(updatedApp);
        Assert.Equal(MerchantApplicationStatus.UnderReview, updatedApp.Status);
    }

    [Fact]
    public async Task RejectDocument_WhenOptionalDocument_DoesNotRevertActiveMerchantStatus()
    {
        var (adminService, db) = CreateServices();
        var merchantId = Guid.NewGuid();
        var appId = Guid.NewGuid();
        var docId = Guid.NewGuid();

        var merchant = new Merchant
        {
            Id = merchantId,
            Name = "Active Merchant Ltd",
            Status = MerchantStatus.Active
        };
        var app = new MerchantApplication
        {
            Id = appId,
            MerchantId = merchantId,
            Status = MerchantApplicationStatus.Approved
        };
        var doc = new MerchantDocument
        {
            Id = docId,
            MerchantId = merchantId,
            ApplicationId = appId,
            DocumentType = "PowerOfAttorney", // Optional / Non-mandatory
            FileName = "poa.pdf",
            StorageRef = "test/poa.pdf",
            Status = MerchantDocumentStatus.Pending
        };

        db.Merchants.Add(merchant);
        db.MerchantApplications.Add(app);
        db.MerchantDocuments.Add(doc);
        await db.SaveChangesAsync();

        var result = await adminService.VerifyDocumentAsync(
            merchantId,
            docId,
            new AdminVerifyDocumentRequest(DocumentVerificationVerdict.Rejected, "Signature unclear"),
            Guid.NewGuid(),
            "admin@alltech.et",
            "127.0.0.1");

        Assert.Equal(MerchantDocumentStatus.Rejected, result.Status);

        var updatedMerchant = await db.Merchants.FindAsync(merchantId);
        Assert.NotNull(updatedMerchant);
        // Status remains Active because document was optional
        Assert.Equal(MerchantStatus.Active, updatedMerchant.Status);

        var updatedApp = await db.MerchantApplications.FindAsync(appId);
        Assert.NotNull(updatedApp);
        // Application remains Approved
        Assert.Equal(MerchantApplicationStatus.Approved, updatedApp.Status);
    }

    [Fact]
    public async Task ApproveApplication_WhenOptionalDocumentIsRejected_AllowsApproval()
    {
        var (adminService, db) = CreateServices();
        var merchantId = Guid.NewGuid();
        var appId = Guid.NewGuid();

        var merchant = new Merchant
        {
            Id = merchantId,
            Name = "Applicant Co",
            Status = MerchantStatus.UnderReview
        };
        var app = new MerchantApplication
        {
            Id = appId,
            MerchantId = merchantId,
            Status = MerchantApplicationStatus.UnderReview
        };
        var optionalDoc = new MerchantDocument
        {
            Id = Guid.NewGuid(),
            MerchantId = merchantId,
            ApplicationId = appId,
            DocumentType = "SupplementaryLetter", // Optional
            FileName = "letter.pdf",
            StorageRef = "test/letter.pdf",
            Status = MerchantDocumentStatus.Rejected
        };

        var doc1 = new MerchantDocument
        {
            Id = Guid.NewGuid(),
            MerchantId = merchantId,
            ApplicationId = appId,
            DocumentType = MerchantDocumentTypes.TinCertificate,
            FileName = "tin.pdf",
            StorageRef = "test/tin.pdf",
            Status = MerchantDocumentStatus.Verified
        };
        var doc2 = new MerchantDocument
        {
            Id = Guid.NewGuid(),
            MerchantId = merchantId,
            ApplicationId = appId,
            DocumentType = MerchantDocumentTypes.BusinessLicense,
            FileName = "license.pdf",
            StorageRef = "test/license.pdf",
            Status = MerchantDocumentStatus.Verified
        };
        var doc3 = new MerchantDocument
        {
            Id = Guid.NewGuid(),
            MerchantId = merchantId,
            ApplicationId = appId,
            DocumentType = MerchantDocumentTypes.CommercialRegistration,
            FileName = "reg.pdf",
            StorageRef = "test/reg.pdf",
            Status = MerchantDocumentStatus.Verified
        };

        db.Merchants.Add(merchant);
        db.MerchantApplications.Add(app);
        db.MerchantDocuments.AddRange(optionalDoc, doc1, doc2, doc3);
        await db.SaveChangesAsync();

        // Should NOT throw approval_blocked_rejected_documents
        var decision = await adminService.ApproveApplicationAsync(
            merchantId,
            new AdminReviewDecisionRequest("All mandatory requirements satisfied"),
            Guid.NewGuid(),
            "compliance@alltech.et",
            "127.0.0.1");

        Assert.Equal(MerchantStatus.Active, decision.NewStatus);
    }

    [Fact]
    public async Task ApproveApplication_WhenRequiredDocumentIsRejected_BlocksApproval()
    {
        var (adminService, db) = CreateServices();
        var merchantId = Guid.NewGuid();
        var appId = Guid.NewGuid();

        var merchant = new Merchant
        {
            Id = merchantId,
            Name = "Applicant Co",
            Status = MerchantStatus.UnderReview
        };
        var app = new MerchantApplication
        {
            Id = appId,
            MerchantId = merchantId,
            Status = MerchantApplicationStatus.UnderReview
        };
        var requiredDoc = new MerchantDocument
        {
            Id = Guid.NewGuid(),
            MerchantId = merchantId,
            ApplicationId = appId,
            DocumentType = MerchantDocumentTypes.TinCertificate, // Mandatory
            FileName = "tin.pdf",
            StorageRef = "test/tin.pdf",
            Status = MerchantDocumentStatus.Rejected
        };

        db.Merchants.Add(merchant);
        db.MerchantApplications.Add(app);
        db.MerchantDocuments.Add(requiredDoc);
        await db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            adminService.ApproveApplicationAsync(
                merchantId,
                new AdminReviewDecisionRequest("Try to approve"),
                Guid.NewGuid(),
                "compliance@alltech.et",
                "127.0.0.1"));

        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("merchant.approval_blocked_rejected_documents", ex.Code);
    }

    [Fact]
    public async Task ApproveApplication_WhenRequiredDocumentIsMissing_BlocksApproval()
    {
        var (adminService, db) = CreateServices();
        var merchantId = Guid.NewGuid();
        var appId = Guid.NewGuid();

        var merchant = new Merchant
        {
            Id = merchantId,
            Name = "Applicant Co",
            Status = MerchantStatus.UnderReview
        };
        var app = new MerchantApplication
        {
            Id = appId,
            MerchantId = merchantId,
            Status = MerchantApplicationStatus.UnderReview
        };

        db.Merchants.Add(merchant);
        db.MerchantApplications.Add(app);
        await db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            adminService.ApproveApplicationAsync(
                merchantId,
                new AdminReviewDecisionRequest("Try to approve without docs"),
                Guid.NewGuid(),
                "compliance@alltech.et",
                "127.0.0.1"));

        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("merchant.approval_blocked_unverified_documents", ex.Code);
    }

    [Fact]
    public async Task ApproveApplication_WhenRequiredDocumentIsPending_BlocksApproval()
    {
        var (adminService, db) = CreateServices();
        var merchantId = Guid.NewGuid();
        var appId = Guid.NewGuid();

        var merchant = new Merchant
        {
            Id = merchantId,
            Name = "Applicant Co",
            Status = MerchantStatus.UnderReview
        };
        var app = new MerchantApplication
        {
            Id = appId,
            MerchantId = merchantId,
            Status = MerchantApplicationStatus.UnderReview
        };
        var doc1 = new MerchantDocument
        {
            Id = Guid.NewGuid(),
            MerchantId = merchantId,
            ApplicationId = appId,
            DocumentType = MerchantDocumentTypes.TinCertificate,
            FileName = "tin.pdf",
            StorageRef = "test/tin.pdf",
            Status = MerchantDocumentStatus.Verified
        };
        var doc2 = new MerchantDocument
        {
            Id = Guid.NewGuid(),
            MerchantId = merchantId,
            ApplicationId = appId,
            DocumentType = MerchantDocumentTypes.BusinessLicense,
            FileName = "license.pdf",
            StorageRef = "test/license.pdf",
            Status = MerchantDocumentStatus.Pending // Not yet verified!
        };
        var doc3 = new MerchantDocument
        {
            Id = Guid.NewGuid(),
            MerchantId = merchantId,
            ApplicationId = appId,
            DocumentType = MerchantDocumentTypes.CommercialRegistration,
            FileName = "reg.pdf",
            StorageRef = "test/reg.pdf",
            Status = MerchantDocumentStatus.Verified
        };

        db.Merchants.Add(merchant);
        db.MerchantApplications.Add(app);
        db.MerchantDocuments.AddRange(doc1, doc2, doc3);
        await db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            adminService.ApproveApplicationAsync(
                merchantId,
                new AdminReviewDecisionRequest("Try to approve with pending doc"),
                Guid.NewGuid(),
                "compliance@alltech.et",
                "127.0.0.1"));

        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("merchant.approval_blocked_unverified_documents", ex.Code);
    }
}
