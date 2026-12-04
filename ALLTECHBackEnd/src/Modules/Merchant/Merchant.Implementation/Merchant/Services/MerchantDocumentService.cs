using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using AllTech.Merchants.Implementation.DTOs;
using AllTech.Merchants.Implementation.HttpClients;
using AllTech.Merchants.Implementation.Interfaces;
using AllTech.Merchants.Infrastructure.DataContexts;
using AllTech.Merchants.Infrastructure.Enums;
using AllTech.Merchants.Infrastructure.Models;
using AllTech.Merchants.Infrastructure.Storage;
using AllTech.Shared.Exceptions;

namespace AllTech.Merchants.Implementation.Services;

public class MerchantDocumentService(
    MerchantDbContext dbContext,
    IFileStorageService fileStorageService,
    IAdminApiClient? adminApiClient = null,
    ILogger<MerchantDocumentService>? logger = null) : IMerchantDocumentService
{
    private const long MaxFileSizeBytes = 10 * 1024 * 1024; // 10MB
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf", ".jpg", ".jpeg", ".png", ".webp"
    };

    private static readonly HashSet<string> AllowedMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "application/pdf", "image/jpeg", "image/png", "image/webp"
    };

    private static bool TypesMatch(string typeA, string typeB)
    {
        if (string.Equals(typeA, typeB, StringComparison.OrdinalIgnoreCase)) return true;
        var normA = NormalizeCode(typeA);
        var normB = NormalizeCode(typeB);
        if (normA == normB) return true;
        if ((normA == "tradelicense" || normA == "businesslicense") &&
            (normB == "tradelicense" || normB == "businesslicense")) return true;
        if ((normA == "commercialregistration" || normA == "memorandum") &&
            (normB == "commercialregistration" || normB == "memorandum")) return true;
        return false;
    }

    private static string NormalizeCode(string s) =>
        s?.Replace("_", "").Replace("-", "").Replace(" ", "").ToLowerInvariant() ?? string.Empty;

    private static MerchantDocumentDto? FindMatchingDoc(Dictionary<string, MerchantDocumentDto> docByType, string code)
    {
        if (docByType.TryGetValue(code, out var exact)) return exact;
        foreach (var (k, v) in docByType)
        {
            if (TypesMatch(k, code)) return v;
        }
        return null;
    }

    public async Task<MerchantKybChecklistDto> GetChecklistAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var merchant = await GetMerchantForUserAsync(userId, cancellationToken);
        return await GetChecklistByMerchantIdAsync(merchant.Id, cancellationToken);
    }

    public async Task<bool> CanAccessLiveModeAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        if (userId == Guid.Empty) return false;

        // Keep eligibility to one database round trip. MerchantUser is the
        // user-to-merchant association; approval itself is stored on Merchant.
        return await dbContext.MerchantUsers
            .AsNoTracking()
            .Where(mu => mu.UserId == userId && mu.MerchantId.HasValue && mu.Status == MerchantUserStatus.Active)
            .OrderByDescending(mu => mu.CreatedAtUtc)
            .Take(1)
            .Select(mu => mu.MerchantId!.Value)
            .AnyAsync(merchantId =>
                dbContext.Merchants.Any(m => m.Id == merchantId &&
                    (m.Status == MerchantStatus.Approved || m.Status == MerchantStatus.Active)) &&
                dbContext.MerchantDocuments.Any(d => d.MerchantId == merchantId) &&
                !dbContext.MerchantDocuments.Any(d => d.MerchantId == merchantId &&
                    d.Status != MerchantDocumentStatus.Verified), cancellationToken);
    }

    public async Task<MerchantKybChecklistDto> GetChecklistByMerchantIdAsync(Guid merchantId, CancellationToken cancellationToken = default)
    {
        var merchant = await dbContext.Merchants
            .AsNoTracking()
            .FirstOrDefaultAsync(m => m.Id == merchantId, cancellationToken);

        if (merchant == null)
        {
            throw new DomainException(404, "merchant.not_found", "Merchant was not found.");
        }
        var docs = await dbContext.MerchantDocuments
            .Where(d => d.MerchantId == merchant.Id)
            .OrderByDescending(d => d.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        await EnsureDocumentsInLegalNameFolderAsync(merchant, docs, cancellationToken);

        var docDtos = docs.Select(MapToDto).ToList();
        var docByType = docDtos
            .GroupBy(d => d.DocumentType, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var requirementItems = new List<MerchantDocumentRequirementItemDto>();
        var handledTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        bool loadedFromAdmin = false;
        if (adminApiClient != null)
        {
            try
            {
                var adminReqs = await adminApiClient.GetMerchantDocumentRequirementsAsync(merchant.Id, cancellationToken);
                if (adminReqs == null || adminReqs.Count == 0)
                {
                    adminReqs = await adminApiClient.GetDocumentTypesAsync("merchant", cancellationToken);
                }

                if (adminReqs != null && adminReqs.Count > 0)
                {
                    var activeAdminReqs = adminReqs.Where(r => r.IsActive).ToList();
                    foreach (var req in activeAdminReqs)
                    {
                        handledTypes.Add(req.Code);
                        var existing = FindMatchingDoc(docByType, req.Code);
                        requirementItems.Add(new MerchantDocumentRequirementItemDto(
                            req.Code,
                            req.Name,
                            req.Description ?? MerchantDocumentTypes.GetDescription(req.Code),
                            req.IsRequired,
                            existing,
                            req.AllowedExtensions,
                            req.AllowedMimeTypes,
                            req.MaxFileSizeBytes > 0 ? req.MaxFileSizeBytes : 10 * 1024 * 1024));
                    }
                    loadedFromAdmin = true;
                }
            }
            catch (Exception ex)
            {
                logger?.LogWarning(ex, "Failed to load document requirements from Admin service for merchant {MerchantId}. Using local fallback.", merchant.Id);
            }
        }

        if (!loadedFromAdmin)
        {
            var configuredSpecs = await GetConfiguredRequirementsCoreAsync(cancellationToken);
            var requiredSpecs = configuredSpecs.Where(r => r.IsActive).OrderBy(r => r.DisplayOrder).ToList();
            foreach (var spec in requiredSpecs)
            {
                handledTypes.Add(spec.DocumentType);
                var existing = FindMatchingDoc(docByType, spec.DocumentType);
                var (defaultExts, defaultMimes) = GetDefaultFormatsForDocType(spec.DocumentType);
                requirementItems.Add(new MerchantDocumentRequirementItemDto(
                    spec.DocumentType,
                    spec.Title,
                    spec.Description,
                    spec.IsMandatory,
                    existing,
                    defaultExts,
                    defaultMimes,
                    10 * 1024 * 1024));
            }
        }

        var additionalDocs = docDtos
            .Where(d => !handledTypes.Any(h => TypesMatch(h, d.DocumentType)))
            .ToList();

        var totalRequired = requirementItems.Count(r => r.IsMandatory);
        var uploadedRequired = requirementItems.Count(r => r.IsMandatory && r.ExistingDocument != null);
        var verifiedRequired = requirementItems.Count(r => r.IsMandatory && r.ExistingDocument?.Status == MerchantDocumentStatus.Verified);

        var canSubmit = totalRequired > 0 &&
                        uploadedRequired == totalRequired &&
                        (merchant.Status == MerchantStatus.Draft || merchant.Status == MerchantStatus.Remediation || merchant.Status == MerchantStatus.Rejected);

        return new MerchantKybChecklistDto(
            merchant.Id,
            merchant.LegalEntityType,
            merchant.Status,
            totalRequired,
            uploadedRequired,
            verifiedRequired,
            canSubmit,
            requirementItems,
            additionalDocs);
    }

    public async Task<IReadOnlyList<MerchantDocumentTypeInfoDto>> GetDocumentTypesAsync(CancellationToken cancellationToken = default)
    {
        if (adminApiClient != null)
        {
            try
            {
                var adminTypes = await adminApiClient.GetDocumentTypesAsync("merchant", cancellationToken);
                if (adminTypes != null && adminTypes.Count > 0)
                {
                    return adminTypes.Where(t => t.IsActive).Select(t => new MerchantDocumentTypeInfoDto(
                        t.Code,
                        t.Name,
                        t.Description,
                        t.AllowedExtensions,
                        t.AllowedMimeTypes,
                        t.MaxFileSizeBytes,
                        t.IsRequired
                    )).ToList();
                }
            }
            catch (Exception ex)
            {
                logger?.LogWarning(ex, "Failed to get document types from Admin client.");
            }
        }

        var local = await GetConfiguredRequirementsCoreAsync(cancellationToken);
        return local.Where(l => l.IsActive).Select(l =>
        {
            var (defaultExts, defaultMimes) = GetDefaultFormatsForDocType(l.DocumentType);
            return new MerchantDocumentTypeInfoDto(
                l.DocumentType,
                l.Title,
                l.Description,
                defaultExts,
                defaultMimes,
                10 * 1024 * 1024,
                l.IsMandatory
            );
        }).ToList();
    }

    public async Task<IReadOnlyList<MerchantDocumentDto>> ListDocumentsAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var merchant = await GetMerchantForUserAsync(userId, cancellationToken);
        var docs = await dbContext.MerchantDocuments
            .Where(d => d.MerchantId == merchant.Id)
            .OrderByDescending(d => d.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        await EnsureDocumentsInLegalNameFolderAsync(merchant, docs, cancellationToken);

        return docs.Select(MapToDto).ToList();
    }

    public async Task<MerchantDocumentDto> UploadDocumentAsync(
        Guid userId,
        string documentType,
        IFormFile file,
        string? remark,
        DateTime? expiresAtUtc,
        CancellationToken cancellationToken = default)
    {
        if (file == null || file.Length == 0)
        {
            throw new DomainException(400, "file.empty", "Uploaded file is empty.");
        }

        var merchant = await GetMerchantForUserAsync(userId, cancellationToken);
        var normalizedDocType = string.IsNullOrWhiteSpace(documentType) ? MerchantDocumentTypes.TinCertificate : documentType.Trim();

        // 1. Fetch dynamic requirements from Admin service if available
        AdminDocumentRequirementDto? adminDocSpec = null;
        if (adminApiClient != null)
        {
            try
            {
                var adminReqs = await adminApiClient.GetMerchantDocumentRequirementsAsync(merchant.Id, cancellationToken);
                adminDocSpec = adminReqs?.FirstOrDefault(r => r.IsActive && (TypesMatch(r.Code, normalizedDocType) || TypesMatch(r.Name, normalizedDocType)));
                if (adminDocSpec == null)
                {
                    var catalog = await adminApiClient.GetDocumentTypesAsync("merchant", cancellationToken);
                    adminDocSpec = catalog?.FirstOrDefault(r => r.IsActive && (TypesMatch(r.Code, normalizedDocType) || TypesMatch(r.Name, normalizedDocType)));
                }
            }
            catch (Exception ex)
            {
                logger?.LogWarning(ex, "Could not fetch dynamic Admin requirements for merchant {MerchantId}. Applying standard validation rules.", merchant.Id);
            }
        }

        if (adminDocSpec == null)
        {
            var configuredSpecs = await GetConfiguredRequirementsCoreAsync(cancellationToken);
            var localSpec = configuredSpecs.FirstOrDefault(s => s.IsActive && (TypesMatch(s.DocumentType, normalizedDocType) || TypesMatch(s.Title, normalizedDocType)));
            if (localSpec != null)
            {
                var (defaultExts, defaultMimes) = GetDefaultFormatsForDocType(localSpec.DocumentType);
                adminDocSpec = new AdminDocumentRequirementDto(
                    localSpec.DocumentType,
                    localSpec.Title,
                    localSpec.Description,
                    defaultExts,
                    defaultMimes,
                    10 * 1024 * 1024,
                    localSpec.IsMandatory,
                    localSpec.IsActive);
            }
        }

        var maxAllowedSize = adminDocSpec != null && adminDocSpec.MaxFileSizeBytes > 0 ? adminDocSpec.MaxFileSizeBytes : MaxFileSizeBytes;
        if (file.Length > maxAllowedSize)
        {
            throw new DomainException(400, "file.too_large", $"File size exceeds the {maxAllowedSize / (1024 * 1024)}MB limit for {(adminDocSpec?.Name ?? normalizedDocType)}.");
        }

        var extension = Path.GetExtension(file.FileName);
        if (adminDocSpec?.AllowedExtensions != null && adminDocSpec.AllowedExtensions.Count > 0)
        {
            var isAllowed = adminDocSpec.AllowedExtensions.Any(ext =>
                string.Equals(ext.TrimStart('.'), extension?.TrimStart('.'), StringComparison.OrdinalIgnoreCase));
            if (!isAllowed)
            {
                throw new DomainException(400, "file.invalid_extension", $"Only [{string.Join(", ", adminDocSpec.AllowedExtensions)}] files are supported for {adminDocSpec.Name}.");
            }
        }
        else if (string.IsNullOrWhiteSpace(extension) || !AllowedExtensions.Contains(extension))
        {
            throw new DomainException(400, "file.invalid_extension", "Only PDF and image files (PNG, JPG, WEBP) are supported.");
        }

        var mimeType = file.ContentType;
        if (!AllowedMimeTypes.Contains(mimeType))
        {
            mimeType = extension.ToLowerInvariant() switch
            {
                ".pdf" => "application/pdf",
                ".png" => "image/png",
                ".jpg" or ".jpeg" => "image/jpeg",
                ".webp" => "image/webp",
                _ => "application/octet-stream"
            };
        }

        // Fraud & Malware Scan: Verify magic bytes & screen for malicious script / binary signatures
        ValidateFileContentAndScan(file);

        // Check if an existing document for this type already exists
        var existingDocs = await dbContext.MerchantDocuments
            .Where(d => d.MerchantId == merchant.Id)
            .ToListAsync(cancellationToken);

        var existingDoc = existingDocs.FirstOrDefault(d =>
            d.DocumentType == normalizedDocType ||
            (adminDocSpec != null && (TypesMatch(d.DocumentType, adminDocSpec.Code) || TypesMatch(d.DocumentType, adminDocSpec.Name))));

        if (existingDoc != null && existingDoc.Status == MerchantDocumentStatus.Verified)
        {
            throw new DomainException(409, "document.already_verified", "This document has already been verified and cannot be replaced.");
        }

        // Find or create active onboarding application
        var application = await dbContext.MerchantApplications
            .Where(a => a.MerchantId == merchant.Id)
            .OrderByDescending(a => a.CreatedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

        if (application == null)
        {
            application = new MerchantApplication
            {
                MerchantId = merchant.Id,
                ApplicationType = MerchantApplicationType.New,
                Status = MerchantApplicationStatus.Draft,
                MetadataJson = "{}"
            };
            dbContext.MerchantApplications.Add(application);
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        var isSubmittedOrLocked = merchant.Status == MerchantStatus.Submitted ||
                                  merchant.Status == MerchantStatus.UnderReview ||
                                  merchant.Status == MerchantStatus.Approved ||
                                  merchant.Status == MerchantStatus.Active ||
                                  merchant.Status == MerchantStatus.Restricted ||
                                  merchant.Status == MerchantStatus.Suspended ||
                                  (application != null && (application.Status == MerchantApplicationStatus.Submitted ||
                                                           application.Status == MerchantApplicationStatus.UnderReview ||
                                                           application.Status == MerchantApplicationStatus.Approved));

        if (isSubmittedOrLocked && (existingDoc == null || existingDoc.Status != MerchantDocumentStatus.Rejected))
        {
            throw new DomainException(400, "application.submitted_locked",
                "Your onboarding application has been submitted for compliance verification. Documents cannot be modified while under review.");
        }

        var folderName = GetMerchantFolder(merchant);
        var normalizedExtension = extension.ToLowerInvariant();
        var docTypeCode = adminDocSpec?.Code ?? normalizedDocType;
        var documentFullName = adminDocSpec?.Name ?? normalizedDocType;
        var cleanFileName = SanitizeDocType(documentFullName);
        var targetFileName = $"{cleanFileName}{normalizedExtension}";

        // Store file physically
        await using var stream = file.OpenReadStream();
        var storageRef = await fileStorageService.SaveAsync(folderName, targetFileName, stream, cancellationToken);

        var metadataJson = JsonSerializer.Serialize(new
        {
            fileSizeBytes = file.Length,
            uploadedByUserId = userId,
            originalFileName = file.FileName,
            uploadedAtUtc = DateTime.UtcNow,
            scanStatus = "Clean",
            documentTitle = documentFullName
        });

        MerchantDocument docEntity;
        var isReplacement = existingDoc != null;
        var previousStatus = existingDoc?.Status.ToString();
        if (existingDoc != null)
        {
            // Delete old physical file if different
            if (!string.IsNullOrWhiteSpace(existingDoc.StorageRef) && existingDoc.StorageRef != storageRef)
            {
                await fileStorageService.DeleteAsync(existingDoc.StorageRef, cancellationToken);
            }

            existingDoc.DocumentType = docTypeCode;
            existingDoc.FileName = targetFileName;
            existingDoc.StorageRef = storageRef;
            existingDoc.MimeType = mimeType;
            existingDoc.Status = MerchantDocumentStatus.Pending;
            existingDoc.Remark = remark;
            existingDoc.ExpiresAtUtc = expiresAtUtc;
            existingDoc.VerifiedAtUtc = null;
            existingDoc.VerifiedByUserId = null;
            existingDoc.MetadataJson = metadataJson;
            existingDoc.UpdatedAtUtc = DateTime.UtcNow;
            docEntity = existingDoc;
        }
        else
        {
            docEntity = new MerchantDocument
            {
                MerchantId = merchant.Id,
                ApplicationId = application?.Id,
                DocumentType = docTypeCode,
                FileName = targetFileName,
                StorageRef = storageRef,
                MimeType = mimeType,
                Status = MerchantDocumentStatus.Pending,
                Remark = remark,
                ExpiresAtUtc = expiresAtUtc,
                MetadataJson = metadataJson
            };
            dbContext.MerchantDocuments.Add(docEntity);
        }

        dbContext.MerchantAuditLogs.Add(new MerchantAuditLog
        {
            MerchantId = merchant.Id,
            ActorUserId = userId == Guid.Empty ? null : userId,
            ActorEmail = string.Empty,
            ActionType = isReplacement ? "DocumentReplaced" : "DocumentUploaded",
            FieldName = docTypeCode,
            OldValue = previousStatus,
            NewValue = MerchantDocumentStatus.Pending.ToString(),
            Reason = isReplacement
                ? $"KYC document {documentFullName} replaced and queued for review."
                : $"KYC document {documentFullName} uploaded and queued for review."
        });

        merchant.UpdatedAtUtc = DateTime.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);

        return MapToDto(docEntity);
    }

    public async Task<(Stream Stream, string ContentType, string FileName)> DownloadDocumentAsync(
        Guid userId,
        Guid documentId,               
        CancellationToken cancellationToken = default)       
    {
        var merchant = await GetMerchantForUserAsync(userId, cancellationToken);
        var document = await dbContext.MerchantDocuments
            .FirstOrDefaultAsync(d => d.Id == documentId && d.MerchantId == merchant.Id, cancellationToken);

        if (document == null)
        {
            throw new DomainException(404, "document.not_found", "Document was not found or does not belong to this merchant.");
        }

        await EnsureDocumentsInLegalNameFolderAsync(merchant, [document], cancellationToken);

        var fileResult = await fileStorageService.OpenReadAsync(document.StorageRef, cancellationToken);
        if (!fileResult.HasValue)
        {
            throw new DomainException(404, "file.missing_from_storage", "Physical document file was not found in storage.");
        }

        var fileName = document.FileName ?? $"{SanitizeDocType(document.DocumentType)}.pdf";
        return (fileResult.Value.Stream, fileResult.Value.ContentType, fileName);
    }

    public async Task DeleteDocumentAsync(Guid userId, Guid documentId, CancellationToken cancellationToken = default)
    {
        var merchant = await GetMerchantForUserAsync(userId, cancellationToken);
        var document = await dbContext.MerchantDocuments
            .FirstOrDefaultAsync(d => d.Id == documentId && d.MerchantId == merchant.Id, cancellationToken);

        if (document == null)
        {
            throw new DomainException(404, "document.not_found", "Document was not found.");
        }

        if (document.Status == MerchantDocumentStatus.Verified)
        {
            throw new DomainException(400, "document.verified_immutable", "Verified regulatory documents cannot be deleted.");
        }

        var application = await dbContext.MerchantApplications
            .Where(a => a.MerchantId == merchant.Id)
            .OrderByDescending(a => a.CreatedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

        var isSubmittedOrLocked = merchant.Status == MerchantStatus.Submitted ||
                                  merchant.Status == MerchantStatus.UnderReview ||
                                  merchant.Status == MerchantStatus.Approved ||
                                  merchant.Status == MerchantStatus.Active ||
                                  merchant.Status == MerchantStatus.Restricted ||
                                  merchant.Status == MerchantStatus.Suspended ||
                                  (application != null && (application.Status == MerchantApplicationStatus.Submitted ||
                                                           application.Status == MerchantApplicationStatus.UnderReview ||
                                                           application.Status == MerchantApplicationStatus.Approved));

        if (isSubmittedOrLocked)
        {
            throw new DomainException(400, "application.submitted_locked",
                "Your onboarding application has been submitted for compliance verification. Documents cannot be removed while under review.");
        }

        if (!string.IsNullOrWhiteSpace(document.StorageRef))
        {
            await fileStorageService.DeleteAsync(document.StorageRef, cancellationToken);
        }

        dbContext.MerchantAuditLogs.Add(new MerchantAuditLog
        {
            MerchantId = merchant.Id,
            ActorUserId = userId == Guid.Empty ? null : userId,
            ActorEmail = string.Empty,
            ActionType = "DocumentDeleted",
            FieldName = document.DocumentType,
            OldValue = document.Status.ToString(),
            NewValue = "Removed",
            Reason = $"KYC document {document.DocumentType} removed from the Account application."
        });

        dbContext.MerchantDocuments.Remove(document);
        merchant.UpdatedAtUtc = DateTime.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<MerchantDocumentDto>> ListMerchantDocumentsForStaffAsync(
        Guid merchantId,
        CancellationToken cancellationToken = default)
    {
        var merchant = await dbContext.Merchants.FirstOrDefaultAsync(m => m.Id == merchantId, cancellationToken);
        var docs = await dbContext.MerchantDocuments
            .Where(d => d.MerchantId == merchantId)
            .OrderByDescending(d => d.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        if (merchant != null)
        {
            await EnsureDocumentsInLegalNameFolderAsync(merchant, docs, cancellationToken);
        }

        return docs.Select(MapToDto).ToList();
    }

    public async Task<(Stream Stream, string ContentType, string FileName)> DownloadDocumentForStaffAsync(
        Guid merchantId,
        Guid documentId,
        CancellationToken cancellationToken = default)
    {
        var document = await dbContext.MerchantDocuments
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.Id == documentId && d.MerchantId == merchantId, cancellationToken);

        if (document == null)
        {
            throw new DomainException(404, "document.not_found", "Document was not found or does not belong to this merchant.");
        }

        var fileResult = await fileStorageService.OpenReadAsync(document.StorageRef, cancellationToken);
        if (!fileResult.HasValue)
        {
            throw new DomainException(404, "file.missing_from_storage", "Physical document file was not found in storage.");
        }

        var fileName = document.FileName ?? $"document_{document.Id}.pdf";
        return (fileResult.Value.Stream, fileResult.Value.ContentType, fileName);
    }

    public async Task<MerchantDocumentDto> ReviewDocumentAsync(
        Guid merchantId,
        Guid documentId,
        ReviewMerchantDocumentRequest request,
        Guid reviewerUserId,
        CancellationToken cancellationToken = default)
    {
        var document = await dbContext.MerchantDocuments
            .FirstOrDefaultAsync(d => d.Id == documentId && d.MerchantId == merchantId, cancellationToken);

        if (document == null)
        {
            throw new DomainException(404, "document.not_found", "Document was not found.");
        }

        document.Status = request.Status;
        document.Remark = request.Remark ?? document.Remark;
        document.VerifiedByUserId = reviewerUserId;
        document.VerifiedAtUtc = DateTime.UtcNow;
        if (request.ExpiresAtUtc.HasValue)
        {
            document.ExpiresAtUtc = request.ExpiresAtUtc.Value;
        }

        document.UpdatedAtUtc = DateTime.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);

        return MapToDto(document);
    }

    private async Task EnsureDocumentsInLegalNameFolderAsync(Merchant merchant, List<MerchantDocument> documents, CancellationToken cancellationToken)
    {
        if (documents.Count == 0)
        {
            return;
        }

        var targetFolder = GetMerchantFolder(merchant);
        var modified = false;

        foreach (var doc in documents)
        {
            if (string.IsNullOrWhiteSpace(doc.StorageRef))
            {
                continue;
            }

            var normalizedRef = doc.StorageRef.Replace('\\', '/');
            var ext = Path.GetExtension(normalizedRef);
            if (string.IsNullOrWhiteSpace(ext) && !string.IsNullOrWhiteSpace(doc.FileName))
            {
                ext = Path.GetExtension(doc.FileName);
            }
            if (string.IsNullOrWhiteSpace(ext))
            {
                ext = ".pdf";
            }

            var expectedFileName = !string.IsNullOrWhiteSpace(doc.FileName)
                ? doc.FileName
                : $"{SanitizeDocType(doc.DocumentType)}{ext.ToLowerInvariant()}";
            var expectedStorageRef = $"{targetFolder}/{expectedFileName}".Replace('\\', '/');

            if (string.Equals(normalizedRef, expectedStorageRef, StringComparison.OrdinalIgnoreCase))
            {
                if (doc.FileName != expectedFileName)
                {
                    doc.FileName = expectedFileName;
                    modified = true;
                }
                continue;
            }

            var newStorageRef = await fileStorageService.MoveAsync(doc.StorageRef, targetFolder, expectedFileName, cancellationToken);
            if (!string.IsNullOrWhiteSpace(newStorageRef))
            {
                doc.StorageRef = newStorageRef;
                doc.FileName = expectedFileName;
                doc.UpdatedAtUtc = DateTime.UtcNow;
                modified = true;
            }
        }

        if (modified)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
    }

    private static string GetMerchantFolder(Merchant merchant)
    {
        if (!string.IsNullOrWhiteSpace(merchant.LegalName))
        {
            return merchant.LegalName.Trim();
        }

        if (!string.IsNullOrWhiteSpace(merchant.Name))
        {
            return merchant.Name.Trim();
        }

        if (!string.IsNullOrWhiteSpace(merchant.TradingName))
        {
            return merchant.TradingName.Trim();
        }

        return merchant.Id.ToString();
    }

    private static string SanitizeDocType(string docType)
    {
        var invalids = Path.GetInvalidFileNameChars();
        var clean = string.Concat(docType.Split(invalids, StringSplitOptions.RemoveEmptyEntries)).Trim();
        return string.IsNullOrWhiteSpace(clean) ? "Document" : clean;
    }

    private async Task<Merchant> GetMerchantForUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (userId != Guid.Empty)
        {
            var merchantUser = await dbContext.MerchantUsers
                .AsNoTracking()
                .Where(mu => mu.UserId == userId && mu.MerchantId.HasValue && mu.Status == MerchantUserStatus.Active)
                .OrderByDescending(mu => mu.CreatedAtUtc)
                .FirstOrDefaultAsync(cancellationToken);

            if (merchantUser?.MerchantId != null)
            {
                var merchantById = await dbContext.Merchants
                    .FirstOrDefaultAsync(m => m.Id == merchantUser.MerchantId.Value, cancellationToken);

                if (merchantById != null)
                {
                    return merchantById;
                }
            }
        }

        throw new DomainException(404, "merchant.not_found", "No active merchant association found for this user.");
    }

    private static MerchantDocumentDto MapToDto(MerchantDocument entity)
    {
        long fileSizeBytes = 0;
        string? storedTitle = null;
        try
        {
            if (!string.IsNullOrWhiteSpace(entity.MetadataJson))
            {
                using var doc = JsonDocument.Parse(entity.MetadataJson);
                if (doc.RootElement.TryGetProperty("fileSizeBytes", out var sizeProp))
                {
                    fileSizeBytes = sizeProp.GetInt64();
                }
                if (doc.RootElement.TryGetProperty("documentTitle", out var titleProp))
                {
                    storedTitle = titleProp.GetString();
                }
            }
        }
        catch { }

        var title = !string.IsNullOrWhiteSpace(storedTitle)
            ? storedTitle
            : (!string.IsNullOrWhiteSpace(entity.FileName)
                ? Path.GetFileNameWithoutExtension(entity.FileName)
                : MerchantDocumentTypes.GetTitle(entity.DocumentType));

        return new MerchantDocumentDto(
            entity.Id,
            entity.MerchantId,
            entity.ApplicationId,
            entity.DocumentType,
            title,
            entity.FileName,
            fileSizeBytes,
            entity.MimeType,
            entity.Status,
            entity.VerifiedAtUtc,
            entity.ExpiresAtUtc,
            entity.Remark,
            entity.CreatedAtUtc,
            DownloadUrl: $"/api/v1/merchants/me/documents/{entity.Id}/file"
        );
    }

    public async Task<IReadOnlyList<KybDocumentRequirementConfigDto>> GetConfiguredRequirementsAsync(
        CancellationToken cancellationToken = default)
    {
        return await GetConfiguredRequirementsCoreAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<KybDocumentRequirementConfigDto>> UpdateConfiguredRequirementsAsync(
        UpdateKybDocumentRequirementsRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.Requirements == null || request.Requirements.Count == 0)
        {
            throw new DomainException(400, "requirements.empty", "Document requirements list cannot be empty.");
        }

        await ConfigLock.WaitAsync(cancellationToken);
        try
        {
            _cachedRequirements = request.Requirements
                .OrderBy(r => r.DisplayOrder)
                .ToList();

            try
            {
                var dir = Path.GetDirectoryName(ConfigFilePath);
                if (!string.IsNullOrWhiteSpace(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                var json = JsonSerializer.Serialize(_cachedRequirements, new JsonSerializerOptions { WriteIndented = true });
                await File.WriteAllTextAsync(ConfigFilePath, json, cancellationToken);
            }
            catch
            {
                // In-memory cache is still active even if file write encounters an issue
            }

            return _cachedRequirements;
        }
        finally
        {
            ConfigLock.Release();
        }
    }

    private static readonly string ConfigFilePath = Path.Combine(AppContext.BaseDirectory, "App_Data", "kyb-requirements.json");
    private static readonly SemaphoreSlim ConfigLock = new(1, 1);
    private static List<KybDocumentRequirementConfigDto>? _cachedRequirements;

    private static readonly List<KybDocumentRequirementConfigDto> DefaultRequirements =
    [
        new(
            MerchantDocumentTypes.TinCertificate,
            MerchantDocumentTypes.GetTitle(MerchantDocumentTypes.TinCertificate),
            MerchantDocumentTypes.GetDescription(MerchantDocumentTypes.TinCertificate),
            IsMandatory: true,
            IsActive: true,
            DisplayOrder: 1
        ),
        new(
            MerchantDocumentTypes.BusinessLicense,
            MerchantDocumentTypes.GetTitle(MerchantDocumentTypes.BusinessLicense),
            MerchantDocumentTypes.GetDescription(MerchantDocumentTypes.BusinessLicense),
            IsMandatory: true,
            IsActive: true,
            DisplayOrder: 2
        ),
        new(
            MerchantDocumentTypes.CommercialRegistration,
            MerchantDocumentTypes.GetTitle(MerchantDocumentTypes.CommercialRegistration),
            MerchantDocumentTypes.GetDescription(MerchantDocumentTypes.CommercialRegistration),
            IsMandatory: true,
            IsActive: true,
            DisplayOrder: 3
        )
    ];

    private static async Task<IReadOnlyList<KybDocumentRequirementConfigDto>> GetConfiguredRequirementsCoreAsync(CancellationToken cancellationToken)
    {
        if (_cachedRequirements != null)
        {
            return _cachedRequirements;
        }

        await ConfigLock.WaitAsync(cancellationToken);
        try
        {
            if (_cachedRequirements != null)
            {
                return _cachedRequirements;
            }

            if (File.Exists(ConfigFilePath))
            {
                try
                {
                    var text = await File.ReadAllTextAsync(ConfigFilePath, cancellationToken);
                    var loaded = JsonSerializer.Deserialize<List<KybDocumentRequirementConfigDto>>(text);
                    if (loaded != null && loaded.Count > 0)
                    {
                        _cachedRequirements = loaded.OrderBy(r => r.DisplayOrder).ToList();
                        return _cachedRequirements;
                    }
                }
                catch
                {
                    // Fall back to default requirements
                }
            }

            _cachedRequirements = DefaultRequirements.ToList();
            return _cachedRequirements;
        }
        finally
        {
            ConfigLock.Release();
        }
    }

    private static (string[] extensions, string[] mimeTypes) GetDefaultFormatsForDocType(string docType)
    {
        var lower = (docType ?? string.Empty).ToLowerInvariant();
        if (lower.Contains("id") || lower.Contains("passport") || lower.Contains("photo"))
        {
            return ([".pdf", ".jpg", ".jpeg", ".png"], ["application/pdf", "image/jpeg", "image/png"]);
        }
        return ([".pdf"], ["application/pdf"]);
    }

    private static void ValidateFileContentAndScan(IFormFile file)
    {
        using var stream = file.OpenReadStream();
        var buffer = new byte[Math.Min(file.Length, 512)];
        var bytesRead = stream.Read(buffer, 0, buffer.Length);
        if (bytesRead < 4)
        {
            throw new DomainException(400, "file.invalid_content", "Uploaded file content is unreadable or truncated.");
        }

        // Fraud & Malware screening: check binary executable headers
        if (buffer[0] == 0x4D && buffer[1] == 0x5A) // Windows MZ executable
        {
            throw new DomainException(400, "file.malware_detected", "Uploaded file contains executable binary signatures and was rejected.");
        }
        if (buffer[0] == 0x7F && buffer[1] == 0x45 && buffer[2] == 0x4C && buffer[3] == 0x46) // Linux ELF executable
        {
            throw new DomainException(400, "file.malware_detected", "Uploaded file contains binary executable headers and was rejected.");
        }

        // Script directives / injection screening
        var headerAscii = System.Text.Encoding.ASCII.GetString(buffer, 0, bytesRead).ToLowerInvariant();
        if (headerAscii.Contains("<?php") || headerAscii.Contains("<script") || headerAscii.StartsWith("#!/"))
        {
            throw new DomainException(400, "file.malware_detected", "Uploaded file contains suspicious script directives and was rejected.");
        }

        // Magic bytes validation for whitelisted document/image formats
        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        var validSignature = ext switch
        {
            ".pdf" => buffer[0] == 0x25 && buffer[1] == 0x50 && buffer[2] == 0x44 && buffer[3] == 0x46, // %PDF
            ".png" => buffer[0] == 0x89 && buffer[1] == 0x50 && buffer[2] == 0x4E && buffer[3] == 0x47, // PNG
            ".jpg" or ".jpeg" => buffer[0] == 0xFF && buffer[1] == 0xD8 && buffer[2] == 0xFF,           // JPEG
            ".webp" => bytesRead >= 12 && buffer[0] == 0x52 && buffer[1] == 0x49 && buffer[2] == 0x46 && buffer[3] == 0x46 &&
                       buffer[8] == 0x57 && buffer[9] == 0x45 && buffer[10] == 0x42 && buffer[11] == 0x50, // RIFF...WEBP
            _ => false
        };

        if (!validSignature)
        {
            throw new DomainException(400, "file.signature_mismatch", "The file content signature does not match its declared file extension.");
        }
    }
}
