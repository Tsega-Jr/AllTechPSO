using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using AllTech.Merchants.Implementation.DTOs;
using AllTech.Merchants.Implementation.Interfaces;
using AllTech.Merchants.Infrastructure.DataContexts;
using AllTech.Merchants.Infrastructure.Enums;
using AllTech.Merchants.Infrastructure.Models;
using AllTech.Merchants.Infrastructure.Storage;
using AllTech.Shared.Exceptions;
using AllTech.Shared.Options;

namespace AllTech.Merchants.Implementation.Services;


public class MerchantAdminService(
    MerchantDbContext dbContext,
    IMerchantDocumentService documentService,
    IFileStorageService fileStorageService,
    IOptions<JwtOptions> jwtOptions) : IMerchantAdminService
{
    private readonly string _signingSecret = string.IsNullOrWhiteSpace(jwtOptions.Value.TokenSecret)
        ? "AllTech_development_jwt_secret_key_minimum_32_characters_long"
        : jwtOptions.Value.TokenSecret;

    // ==========================================
    // MR-01: Merchant List with Search, Filters & Paging
    // ==========================================
    public async Task<AdminPagedResult<AdminMerchantListItemDto>> ListMerchantsAsync(
        AdminMerchantListQuery query,
        CancellationToken cancellationToken = default)
    {
        var page = query.Page < 1 ? 1 : query.Page;
        var pageSize = query.PageSize is < 1 or > 100 ? 20 : query.PageSize;

        var baseQuery = dbContext.Merchants.AsNoTracking().AsQueryable();

        // 1. Text Search across Name, LegalName, TradingName, Phone, Email, RegistrationNumber, or TIN
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var searchTerm = query.Search.Trim();
            var search = searchTerm.ToLower();
            var tinFilter = JsonSerializer.Serialize(new { tin = searchTerm });
            baseQuery = baseQuery.Where(m =>
                (m.Name != null && m.Name.ToLower().Contains(search)) ||
                (m.LegalName != null && m.LegalName.ToLower().Contains(search)) ||
                (m.TradingName != null && m.TradingName.ToLower().Contains(search)) ||
                (m.SupportPhone != null && m.SupportPhone.ToLower().Contains(search)) ||
                (m.SupportEmail != null && m.SupportEmail.ToLower().Contains(search)) ||
                (m.RegistrationNumber != null && m.RegistrationNumber.ToLower().Contains(search)) ||
                EF.Functions.JsonContains(m.MetadataJson, tinFilter));
        }

        // 2. Status Filter
        if (query.Status.HasValue)
        {
            baseQuery = baseQuery.Where(m => m.Status == query.Status.Value);
        }

        // 3. Risk Tier Filter
        if (query.RiskTier.HasValue)
        {
            baseQuery = baseQuery.Where(m => m.RiskTier == query.RiskTier.Value);
        }

        // 4. Date Range Filter
        if (query.FromUtc.HasValue)
        {
            baseQuery = baseQuery.Where(m => m.CreatedAtUtc >= query.FromUtc.Value);
        }
        if (query.ToUtc.HasValue)
        {
            baseQuery = baseQuery.Where(m => m.CreatedAtUtc <= query.ToUtc.Value);
        }

        var totalCount = await baseQuery.CountAsync(cancellationToken);

        // 5. Dynamic Sorting
        var isAsc = string.Equals(query.SortDirection, "asc", StringComparison.OrdinalIgnoreCase);
        var sortBy = query.SortBy?.ToLowerInvariant() ?? "createdat";

        baseQuery = sortBy switch
        {
            "name" => isAsc ? baseQuery.OrderBy(m => m.Name) : baseQuery.OrderByDescending(m => m.Name),
            "status" => isAsc ? baseQuery.OrderBy(m => m.Status) : baseQuery.OrderByDescending(m => m.Status),
            "risktier" => isAsc ? baseQuery.OrderBy(m => m.RiskTier) : baseQuery.OrderByDescending(m => m.RiskTier),
            _ => isAsc ? baseQuery.OrderBy(m => m.CreatedAtUtc) : baseQuery.OrderByDescending(m => m.CreatedAtUtc)
        };

        var merchants = await baseQuery
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var merchantIds = merchants.Select(m => m.Id).ToList();

        // Load document summary for each merchant to compute kybState
        var docSummaries = await dbContext.MerchantDocuments
            .AsNoTracking()
            .Where(d => merchantIds.Contains(d.MerchantId))
            .GroupBy(d => d.MerchantId)
            .Select(g => new
            {
                MerchantId = g.Key,
                Total = g.Count(),
                Verified = g.Count(d => d.Status == MerchantDocumentStatus.Verified),
                Rejected = g.Count(d => d.Status == MerchantDocumentStatus.Rejected)
            })
            .ToDictionaryAsync(x => x.MerchantId, cancellationToken);

        var items = merchants.Select(m =>
        {
            var tin = ExtractTin(m.MetadataJson);

            // Compute KybState
            var kybState = MerchantKybState.NotSubmitted;
            if (docSummaries.TryGetValue(m.Id, out var docs) && docs.Total > 0)
            {
                if (docs.Rejected > 0)
                {
                    kybState = MerchantKybState.RemediationRequired;
                }
                else if (docs.Verified == docs.Total)
                {
                    kybState = MerchantKybState.Verified;
                }
                else
                {
                    kybState = MerchantKybState.UnderReview;
                }
            }
            else if (m.Status == MerchantStatus.Submitted || m.Status == MerchantStatus.UnderReview)
            {
                kybState = MerchantKybState.UnderReview;
            }

            return new AdminMerchantListItemDto(
                m.Id,
                m.Name,
                m.LegalName,
                m.TradingName,
                tin,
                m.SupportPhone,
                m.SupportEmail,
                m.Status,
                m.RiskTier,
                kybState,
                m.LegalEntityType,
                m.RegistrationNumber,
                m.BusinessSector,
                m.CreatedAtUtc,
                m.UpdatedAtUtc);
        }).ToList();

        // Optional post-filter on KybState if specified
        if (query.KybState.HasValue)
        {
            items = items
                .Where(i => i.KybState == query.KybState.Value)
                .ToList();
        }

        var totalPages = (int)Math.Ceiling((double)totalCount / pageSize);

        return new AdminPagedResult<AdminMerchantListItemDto>(page, pageSize, totalCount, totalPages, items);
    }

    // ==========================================
    // MR-02: Merchant Profile & Hierarchy (Contacts Masked)
    // ==========================================
    public async Task<AdminMerchantProfileDto> GetMerchantProfileAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var merchant = await dbContext.Merchants
            .AsNoTracking()
            .FirstOrDefaultAsync(m => m.Id == id, cancellationToken)
            ?? throw new DomainException(404, "merchant.not_found", $"Merchant with ID '{id}' was not found.");

        string? parentMerchantName = null;
        if (merchant.ParentMerchantId.HasValue)
        {
            parentMerchantName = await dbContext.Merchants
                .AsNoTracking()
                .Where(m => m.Id == merchant.ParentMerchantId.Value)
                .Select(m => m.Name)
                .FirstOrDefaultAsync(cancellationToken);
        }

        // Load direct child merchants or hierarchy items
        var childMerchants = await dbContext.Merchants
            .AsNoTracking()
            .Where(m => m.ParentMerchantId == merchant.Id)
            .Select(m => new AdminMerchantHierarchyItemDto(
                m.Id,
                m.Name,
                m.Status,
                MerchantHierarchyRelationship.SubMerchant))
            .ToListAsync(cancellationToken);

        var tin = ExtractTin(merchant.MetadataJson);

        var hierarchy = new AdminMerchantHierarchyDto(
            merchant.ParentMerchantId,
            parentMerchantName,
            childMerchants);

        return new AdminMerchantProfileDto(
            merchant.Id,
            merchant.Name,
            merchant.LegalName,
            merchant.TradingName,
            tin,
            merchant.Status,
            merchant.RiskTier,
            merchant.LegalEntityType,
            merchant.RegistrationNumber,
            merchant.BusinessSector,
            merchant.PhysicalAddress,
            merchant.Website,
            merchant.DefaultCurrency,
            merchant.Country,
            merchant.SettlementCurrency,
            DataMaskingHelper.MaskPhone(merchant.SupportPhone),
            DataMaskingHelper.MaskEmail(merchant.SupportEmail),
            hierarchy,
            merchant.CreatedAtUtc,
            merchant.ActivatedAtUtc,
            merchant.SuspendedAtUtc,
            merchant.ClosedAtUtc);
    }

    // ==========================================
    // MR-03: Review Aggregate (Business Info, Beneficial Owners, Representatives, Masked Settlement Account, Checklist, Notes)
    // ==========================================
    public async Task<AdminMerchantReviewDetailDto> GetMerchantReviewAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var merchant = await dbContext.Merchants
            .AsNoTracking()
            .Include(m => m.BeneficialOwners)
            .Include(m => m.Users)
            .Include(m => m.Applications)
            .Include(m => m.ComplianceReviews)
            .FirstOrDefaultAsync(m => m.Id == id, cancellationToken)
            ?? throw new DomainException(404, "merchant.not_found", $"Merchant with ID '{id}' was not found.");

        var tin = ExtractTin(merchant.MetadataJson);

        var businessInfo = new AdminMerchantBusinessInfoDto(
            merchant.LegalName ?? merchant.Name,
            merchant.TradingName,
            tin,
            merchant.RegistrationNumber,
            merchant.BusinessSector,
            merchant.PhysicalAddress,
            merchant.Website,
            merchant.LegalEntityType,
            merchant.Status,
            merchant.RiskTier);

        var beneficialOwners = merchant.BeneficialOwners
            .OrderBy(b => b.FullName)
            .Select(b => new AdminBeneficialOwnerDto(
                b.Id,
                b.FullName,
                b.OwnershipPercentage,
                b.Nationality,
                b.IdType,
                b.DateOfBirth,
                b.IsPep,
                b.PepCheckedAtUtc))
            .ToList();

        var representatives = merchant.Users
            .OrderBy(u => u.FullName)
            .Select(u => new AdminRepresentativeDto(
                u.UserId ?? Guid.Empty,
                u.FullName ?? string.Empty,
                DataMaskingHelper.MaskEmail(u.Email),
                DataMaskingHelper.MaskPhone(u.Phone),
                u.Status))
            .ToList();

        // Settlement Account (Masked)
        AdminMaskedSettlementAccountDto? settlementAccountDto = null;
        var settlementAccount = await dbContext.SettlementAccounts
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.MerchantId == merchant.Id, cancellationToken);

        if (settlementAccount != null)
        {
            var status = settlementAccount.Status;
            var verifiedAt = settlementAccount.VerifiedAtUtc;
            if (status == SettlementAccountStatus.PendingVerification
                && settlementAccount.VerificationHoldExpiresAtUtc.HasValue
                && settlementAccount.VerificationHoldExpiresAtUtc.Value <= DateTime.UtcNow)
            {
                status = SettlementAccountStatus.Verified;
                verifiedAt ??= settlementAccount.VerificationHoldExpiresAtUtc.Value;
            }

            settlementAccountDto = new AdminMaskedSettlementAccountDto(
                settlementAccount.Id,
                settlementAccount.ProviderCode,
                DataMaskingHelper.MaskAccountNumber(settlementAccount.AccountNumber),
                settlementAccount.AccountHolderName,
                settlementAccount.Currency,
                status,
                verifiedAt,
                BankName: settlementAccount.ProviderCode,
                ProviderName: settlementAccount.ProviderCode);
        }

        // Compliance Document Checklist
        var checklist = await documentService.GetChecklistByMerchantIdAsync(merchant.Id, cancellationToken);

        // Compliance Review Notes
        var notes = merchant.ComplianceReviews
            .Where(r => !string.IsNullOrWhiteSpace(r.Notes))
            .OrderByDescending(r => r.CreatedAtUtc)
            .Select(r => new AdminReviewNoteDto(
                r.Id,
                r.MerchantId,
                r.ReviewerUserId,
                null, // ReviewerEmail is not stored on ComplianceReview entity
                r.ReviewType,
                r.Notes!,
                r.CreatedAtUtc))
            .ToList();

        var activeApp = merchant.Applications.OrderByDescending(a => a.CreatedAtUtc).FirstOrDefault();

        return new AdminMerchantReviewDetailDto(
            merchant.Id,
            businessInfo,
            beneficialOwners,
            representatives,
            settlementAccountDto,
            checklist,
            notes,
            merchant.Status,
            activeApp?.Status);
    }

    // ==========================================
    // MR-04: Merchant Documents Metadata
    // ==========================================
    public async Task<IReadOnlyList<AdminMerchantDocumentDto>> ListMerchantDocumentsAsync(
        Guid merchantId,
        CancellationToken cancellationToken = default)
    {
        if (!await dbContext.Merchants.AnyAsync(m => m.Id == merchantId, cancellationToken))
        {
            throw new DomainException(404, "merchant.not_found", "Merchant not found.");
        }

        var docs = await dbContext.MerchantDocuments
            .AsNoTracking()
            .Where(d => d.MerchantId == merchantId)
            .OrderByDescending(d => d.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        return docs.Select(d =>
        {
            var scanStatus = "Clean";
            string? rejectionReason = null;
            string? storedTitle = null;
            long fileSizeBytes = 0;
            try
            {
                if (!string.IsNullOrWhiteSpace(d.MetadataJson))
                {
                    using var doc = JsonDocument.Parse(d.MetadataJson);
                    if (doc.RootElement.TryGetProperty("scanStatus", out var scanProp))
                    {
                        scanStatus = scanProp.GetString() ?? "Clean";
                    }
                    if (doc.RootElement.TryGetProperty("documentTitle", out var titleProp))
                    {
                        storedTitle = titleProp.GetString();
                    }
                    if (doc.RootElement.TryGetProperty("fileSizeBytes", out var sizeProp))
                    {
                        fileSizeBytes = sizeProp.GetInt64();
                    }
                }
            }
            catch { }

            var docTitle = !string.IsNullOrWhiteSpace(storedTitle)
                ? storedTitle
                : (!string.IsNullOrWhiteSpace(d.FileName)
                    ? Path.GetFileNameWithoutExtension(d.FileName)
                    : MerchantDocumentTypes.GetTitle(d.DocumentType));

            return new AdminMerchantDocumentDto(
                d.Id,
                d.MerchantId,
                d.DocumentType,
                docTitle,
                d.FileName,
                fileSizeBytes,
                d.MimeType,
                d.Status,
                scanStatus,
                d.ExpiresAtUtc,
                d.CreatedAtUtc,
                d.VerifiedAtUtc,
                rejectionReason,
                d.Remark);
        }).ToList();
    }

    // ==========================================
    // MR-05: Signed Link (5 min, one-use/time-bound, audited)
    // ==========================================
    public async Task<AdminDocumentAccessLinkDto> CreateDocumentAccessLinkAsync(
        Guid merchantId,
        Guid documentId,
        Guid actorId,
        string? actorEmail,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var document = await dbContext.MerchantDocuments
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.Id == documentId && d.MerchantId == merchantId, cancellationToken)
            ?? throw new DomainException(404, "document.not_found", "Requested document not found for this merchant.");

        var expiresAtUtc = DateTime.UtcNow.AddMinutes(5);
        var expiresUnix = new DateTimeOffset(expiresAtUtc).ToUnixTimeSeconds();
        var nonce = Guid.NewGuid().ToString("N");

        // Payload: merchantId:documentId:actorId:expiresUnix:nonce
        var rawPayload = $"{merchantId:D}:{documentId:D}:{actorId:D}:{expiresUnix}:{nonce}";
        var signature = ComputeHmacSha256(rawPayload, _signingSecret);
        var token = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{rawPayload}|{signature}"))
            .Replace("+", "-").Replace("/", "_").Replace("=", "");

        // Audit link generation
        dbContext.MerchantAuditLogs.Add(new MerchantAuditLog
        {
            MerchantId = merchantId,
            ActorUserId = actorId == Guid.Empty ? null : actorId,
            ActorEmail = actorEmail ?? string.Empty,
            ActionType = "DocumentAccessLinkGenerated",
            FieldName = "DocumentAccess",
            OldValue = null,
            NewValue = documentId.ToString(),
            IpAddress = ipAddress,
            Reason = $"Signed temporary access link generated for '{document.FileName}' ({document.DocumentType})."
        });

        await dbContext.SaveChangesAsync(cancellationToken);

        var relativeUrl = $"/api/v1/admin/merchants/{merchantId}/documents/{documentId}/file?token={token}";

        return new AdminDocumentAccessLinkDto(relativeUrl, expiresAtUtc, 300);
    }

    // MR-05: Stream file using validated token
    public async Task<(Stream Stream, string ContentType, string FileName)> DownloadDocumentWithTokenAsync(
        Guid merchantId,
        Guid documentId,
        string token,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new DomainException(403, "access_link.invalid", "Access token is required.");
        }

        // Validate HMAC and expiration
        var (isValid, payloadMerchantId, payloadDocId, actorId) = ValidateToken(token, _signingSecret);
        if (!isValid || payloadMerchantId != merchantId || payloadDocId != documentId)
        {
            throw new DomainException(403, "access_link.expired_or_invalid", "The document access link has expired or has an invalid signature.");
        }

        var document = await dbContext.MerchantDocuments
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.Id == documentId && d.MerchantId == merchantId, cancellationToken)
            ?? throw new DomainException(404, "document.not_found", "Document not found.");

        var fileResult = await fileStorageService.OpenReadAsync(document.StorageRef, cancellationToken);
        if (fileResult is null)
        {
            throw new DomainException(404, "document.file_missing", "Physical file not found in storage.");
        }

        // Audit file access
        dbContext.MerchantAuditLogs.Add(new MerchantAuditLog
        {
            MerchantId = merchantId,
            ActorUserId = actorId,
            ActorEmail = "staff-access-link",
            ActionType = "DocumentFileDownloaded",
            FieldName = "DocumentFile",
            OldValue = null,
            NewValue = documentId.ToString(),
            IpAddress = ipAddress,
            Reason = $"Compliance document '{document.FileName}' viewed/downloaded via signed access link."
        });

        await dbContext.SaveChangesAsync(cancellationToken);

        var contentType = document.MimeType ?? fileResult.Value.ContentType ?? "application/octet-stream";
        var fileName = document.FileName ?? $"document_{document.Id}.pdf";

        return (fileResult.Value.Stream, contentType, fileName);
    }

    // ==========================================
    // MR-06: Document Verdict Verification/Rejection
    // ==========================================
    public async Task<AdminMerchantDocumentDto> VerifyDocumentAsync(
        Guid merchantId,
        Guid documentId,
        AdminVerifyDocumentRequest request,
        Guid reviewerUserId,
        string? reviewerEmail,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        if (request.Verdict == DocumentVerificationVerdict.Rejected && string.IsNullOrWhiteSpace(request.Reason))
        {
            throw new DomainException(400, "document.rejection_reason_required", "A reason is mandatory when rejecting a compliance document.");
        }

        var document = await dbContext.MerchantDocuments
            .FirstOrDefaultAsync(d => d.Id == documentId && d.MerchantId == merchantId, cancellationToken)
            ?? throw new DomainException(404, "document.not_found", "Document not found for this merchant.");

        var oldStatus = document.Status.ToString();
        var newStatus = request.Verdict == DocumentVerificationVerdict.Verified ? MerchantDocumentStatus.Verified : MerchantDocumentStatus.Rejected;
        var now = DateTime.UtcNow;

        document.Status = newStatus;
        document.VerifiedAtUtc = now;
        document.VerifiedByUserId = reviewerUserId == Guid.Empty ? null : reviewerUserId;
        if (request.ExpiresAtUtc.HasValue)
        {
            document.ExpiresAtUtc = request.ExpiresAtUtc.Value;
        }

        // Save rejection reason in MetadataJson
        var metadata = new Dictionary<string, object?>();
        try
        {
            if (!string.IsNullOrWhiteSpace(document.MetadataJson))
            {
                var existing = JsonSerializer.Deserialize<Dictionary<string, object?>>(document.MetadataJson);
                if (existing != null) metadata = existing;
            }
        }
        catch { }

        if (request.Verdict == DocumentVerificationVerdict.Rejected)
        {
            metadata["rejectionReason"] = request.Reason?.Trim();
        }
        else
        {
            metadata.Remove("rejectionReason");
        }
        metadata["lastReviewedAt"] = now;
        metadata["lastReviewerUserId"] = reviewerUserId;
        document.MetadataJson = JsonSerializer.Serialize(metadata);

        // When rejecting a REQUIRED document, revert merchant status back to UnderReview if applicable
        if (request.Verdict == DocumentVerificationVerdict.Rejected)
        {
            var isRequired = await IsDocumentRequiredAsync(merchantId, document.DocumentType, cancellationToken);
            if (isRequired)
            {
                var merchant = await dbContext.Merchants
                    .Include(m => m.Applications)
                    .FirstOrDefaultAsync(m => m.Id == merchantId, cancellationToken);

                if (merchant != null && 
                    (merchant.Status == MerchantStatus.Submitted || 
                     merchant.Status == MerchantStatus.UnderReview ||
                     merchant.Status == MerchantStatus.Approved ||
                     merchant.Status == MerchantStatus.Active))
                {
                    var oldMerchantStatus = merchant.Status;
                    merchant.Status = MerchantStatus.UnderReview;
                    merchant.UpdatedAtUtc = now;

                    // Also update the application status
                    var activeApp = merchant.Applications.OrderByDescending(a => a.CreatedAtUtc).FirstOrDefault();
                    if (activeApp != null)
                    {
                        activeApp.Status = MerchantApplicationStatus.UnderReview;
                        activeApp.UpdatedAtUtc = now;
                    }

                    // Log the status change
                    if (oldMerchantStatus != MerchantStatus.UnderReview)
                    {
                        dbContext.MerchantStatusHistories.Add(new MerchantStatusHistory
                        {
                            MerchantId = merchantId,
                            OldStatus = oldMerchantStatus.ToString(),
                            NewStatus = MerchantStatus.UnderReview.ToString(),
                            Reason = $"Required document '{document.DocumentType}' was rejected - merchant status reverted to UnderReview",
                            Notes = $"Automatic status change due to required document rejection by {reviewerEmail ?? reviewerUserId.ToString()}"
                        });
                    }
                }
            }
        }

        // Record in ComplianceReviews
        dbContext.ComplianceReviews.Add(new ComplianceReview
        {
            MerchantId = merchantId,
            ReviewerUserId = reviewerUserId == Guid.Empty ? null : reviewerUserId,
            ReviewType = ComplianceReviewType.Kyb,
            Outcome = request.Verdict == DocumentVerificationVerdict.Verified ? ComplianceReviewOutcome.Approve : ComplianceReviewOutcome.Reject,
            Notes = $"Document '{document.DocumentType}' ({document.FileName}) verdict: {request.Verdict}." +
                    (string.IsNullOrWhiteSpace(request.Reason) ? string.Empty : $" Reason: {request.Reason.Trim()}")
        });

        // Record in MerchantAuditLogs
        dbContext.MerchantAuditLogs.Add(new MerchantAuditLog
        {
            MerchantId = merchantId,
            ActorUserId = reviewerUserId == Guid.Empty ? null : reviewerUserId,
            ActorEmail = reviewerEmail ?? string.Empty,
            ActionType = "DocumentVerificationVerdict",
            FieldName = document.DocumentType,
            OldValue = oldStatus,
            NewValue = newStatus.ToString(),
            IpAddress = ipAddress,
            Reason = request.Reason?.Trim() ?? $"Verdict {request.Verdict} applied by compliance reviewer."
        });

        await dbContext.SaveChangesAsync(cancellationToken);

        string? storedTitle = null;
        long fileSizeBytes = 0;
        try
        {
            if (!string.IsNullOrWhiteSpace(document.MetadataJson))
            {
                using var doc = JsonDocument.Parse(document.MetadataJson);
                if (doc.RootElement.TryGetProperty("documentTitle", out var titleProp))
                {
                    storedTitle = titleProp.GetString();
                }
                if (doc.RootElement.TryGetProperty("fileSizeBytes", out var sizeProp))
                {
                    fileSizeBytes = sizeProp.GetInt64();
                }
            }
        }
        catch { }

        var docTitle = !string.IsNullOrWhiteSpace(storedTitle)
            ? storedTitle
            : (!string.IsNullOrWhiteSpace(document.FileName)
                ? Path.GetFileNameWithoutExtension(document.FileName)
                : MerchantDocumentTypes.GetTitle(document.DocumentType));

        return new AdminMerchantDocumentDto(
            document.Id,
            document.MerchantId,
            document.DocumentType,
            docTitle,
            document.FileName,
            fileSizeBytes,
            document.MimeType,
            document.Status,
            "Clean",
            document.ExpiresAtUtc,
            document.CreatedAtUtc,
            document.VerifiedAtUtc,
            request.Verdict == DocumentVerificationVerdict.Rejected ? request.Reason?.Trim() : null,
            document.Remark);
    }

    // ==========================================
    // MR-07: Insert-only Reviewer Notes
    // ==========================================
    public async Task<AdminReviewNoteDto> AddReviewNoteAsync(
        Guid merchantId,
        AdminAddReviewNoteRequest request,
        Guid reviewerUserId,
        string? reviewerEmail,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Notes))
        {
            throw new DomainException(400, "review_notes.required", "Review note content is required.");
        }

        var merchantExists = await dbContext.Merchants.AnyAsync(m => m.Id == merchantId, cancellationToken);
        if (!merchantExists)
        {
            throw new DomainException(404, "merchant.not_found", "Merchant not found.");
        }

        var noteText = request.Notes.Trim();
        var review = new ComplianceReview
        {
            MerchantId = merchantId,
            ReviewerUserId = reviewerUserId == Guid.Empty ? null : reviewerUserId,
            ReviewType = ComplianceReviewType.Kyb,
            Outcome = null,
            Notes = noteText
        };

        dbContext.ComplianceReviews.Add(review);

        dbContext.MerchantAuditLogs.Add(new MerchantAuditLog
        {
            MerchantId = merchantId,
            ActorUserId = reviewerUserId == Guid.Empty ? null : reviewerUserId,
            ActorEmail = reviewerEmail ?? string.Empty,
            ActionType = "ComplianceReviewNoteAdded",
            FieldName = "ComplianceNotes",
            OldValue = null,
            NewValue = noteText.Length > 200 ? noteText[..200] + "..." : noteText,
            IpAddress = ipAddress,
            Reason = "Reviewer note added by staff."
        });

        await dbContext.SaveChangesAsync(cancellationToken);

        return new AdminReviewNoteDto(
            review.Id,
            review.MerchantId,
            review.ReviewerUserId,
            reviewerEmail,
            review.ReviewType,
            review.Notes,
            review.CreatedAtUtc);
    }

    // ==========================================
    // MR-08: Decision & State Machine (start-review, request-information, reject)
    // ==========================================
    public async Task<AdminMerchantDecisionResultDto> StartReviewAsync(
        Guid merchantId,
        Guid reviewerUserId,
        string? reviewerEmail,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var merchant = await dbContext.Merchants
            .Include(m => m.Applications)
            .FirstOrDefaultAsync(m => m.Id == merchantId, cancellationToken)
            ?? throw new DomainException(404, "merchant.not_found", "Merchant not found.");

        // State Machine validation: Can start review from Submitted, Remediation, or Rejected status
        if (merchant.Status != MerchantStatus.Submitted && merchant.Status != MerchantStatus.Remediation && merchant.Status != MerchantStatus.Rejected)
        {
            throw new DomainException(400, "merchant.invalid_transition",
                $"Cannot start review for merchant in '{merchant.Status}' status. Merchant must be in 'Submitted', 'Remediation', or 'Rejected' state.");
        }

        var oldStatus = merchant.Status;
        var newStatus = MerchantStatus.UnderReview;
        var now = DateTime.UtcNow;

        merchant.Status = newStatus;
        merchant.UpdatedAtUtc = now;

        var activeApp = merchant.Applications.OrderByDescending(a => a.CreatedAtUtc).FirstOrDefault();
        if (activeApp != null)
        {
            activeApp.Status = MerchantApplicationStatus.UnderReview;
            activeApp.UpdatedAtUtc = now;
        }

        dbContext.MerchantStatusHistories.Add(new MerchantStatusHistory
        {
            MerchantId = merchant.Id,
            OldStatus = oldStatus.ToString(),
            NewStatus = newStatus.ToString(),
            Reason = oldStatus == MerchantStatus.Rejected ? "Compliance officer re-opened review process for rejected merchant" : "Compliance officer started formal review process",
            Notes = $"Review started by {reviewerEmail ?? reviewerUserId.ToString()}"
        });

        dbContext.MerchantAuditLogs.Add(new MerchantAuditLog
        {
            MerchantId = merchant.Id,
            ActorUserId = reviewerUserId == Guid.Empty ? null : reviewerUserId,
            ActorEmail = reviewerEmail ?? string.Empty,
            ActionType = "MerchantStatusTransition",
            FieldName = "Status",
            OldValue = oldStatus.ToString(),
            NewValue = newStatus.ToString(),
            IpAddress = ipAddress,
            Reason = "Compliance review started."
        });

        await dbContext.SaveChangesAsync(cancellationToken);

        return new AdminMerchantDecisionResultDto(
            merchant.Id,
            oldStatus,
            newStatus,
            "Compliance review initiated",
            now,
            reviewerEmail);
    }

    public async Task<AdminMerchantDecisionResultDto> RequestInformationAsync(
        Guid merchantId,
        AdminReviewDecisionRequest request,
        Guid reviewerUserId,
        string? reviewerEmail,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            throw new DomainException(400, "decision.reason_required", "A specific reason is mandatory when requesting additional merchant information.");
        }

        var merchant = await dbContext.Merchants
            .Include(m => m.Applications)
            .FirstOrDefaultAsync(m => m.Id == merchantId, cancellationToken)
            ?? throw new DomainException(404, "merchant.not_found", "Merchant not found.");

        // State Machine validation: Can request information from UnderReview or Rejected
        if (merchant.Status != MerchantStatus.UnderReview && merchant.Status != MerchantStatus.Rejected)
        {
            throw new DomainException(400, "merchant.invalid_transition",
                $"Cannot request information for merchant in '{merchant.Status}' status. Application must be 'UnderReview' or 'Rejected'.");
        }

        var oldStatus = merchant.Status;
        var newStatus = MerchantStatus.Remediation;
        var reason = request.Reason.Trim();
        var now = DateTime.UtcNow;

        merchant.Status = newStatus;
        merchant.UpdatedAtUtc = now;

        var activeApp = merchant.Applications.OrderByDescending(a => a.CreatedAtUtc).FirstOrDefault();
        if (activeApp != null)
        {
            activeApp.Status = MerchantApplicationStatus.Remediation;
            activeApp.DecisionReason = reason;
            activeApp.UpdatedAtUtc = now;
        }

        dbContext.MerchantStatusHistories.Add(new MerchantStatusHistory
        {
            MerchantId = merchant.Id,
            OldStatus = oldStatus.ToString(),
            NewStatus = newStatus.ToString(),
            Reason = reason,
            Notes = $"Information requested by {reviewerEmail ?? reviewerUserId.ToString()}"
        });

        dbContext.MerchantAuditLogs.Add(new MerchantAuditLog
        {
            MerchantId = merchant.Id,
            ActorUserId = reviewerUserId == Guid.Empty ? null : reviewerUserId,
            ActorEmail = reviewerEmail ?? string.Empty,
            ActionType = "MerchantStatusTransition",
            FieldName = "Status",
            OldValue = oldStatus.ToString(),
            NewValue = newStatus.ToString(),
            IpAddress = ipAddress,
            Reason = reason
        });

        await dbContext.SaveChangesAsync(cancellationToken);

        return new AdminMerchantDecisionResultDto(
            merchant.Id,
            oldStatus,
            newStatus,
            reason,
            now,
            reviewerEmail);
    }

    public async Task<AdminMerchantDecisionResultDto> ApproveApplicationAsync(
        Guid merchantId,
        AdminReviewDecisionRequest? request,
        Guid reviewerUserId,
        string? reviewerEmail,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var merchant = await dbContext.Merchants
            .Include(m => m.Applications)
            .FirstOrDefaultAsync(m => m.Id == merchantId, cancellationToken)
            ?? throw new DomainException(404, "merchant.not_found", "Merchant not found.");

        if (merchant.Status == MerchantStatus.Active ||
            merchant.Status == MerchantStatus.Closed)
        {
            throw new DomainException(400, "merchant.invalid_transition",
                $"Cannot approve merchant currently in '{merchant.Status}' status.");
        }

        // A merchant cannot become live until every mandatory document is verified.
        var documents = await dbContext.MerchantDocuments
            .Where(d => d.MerchantId == merchantId)
            .ToListAsync(cancellationToken);

        var rejectedDocs = documents.Where(d => d.Status == MerchantDocumentStatus.Rejected).ToList();
        if (rejectedDocs.Any())
        {
            var rejectedRequiredDocs = new List<MerchantDocument>();
            foreach (var doc in rejectedDocs)
            {
                if (await IsDocumentRequiredAsync(merchantId, doc.DocumentType, cancellationToken))
                {
                    rejectedRequiredDocs.Add(doc);
                }
            }

            if (rejectedRequiredDocs.Any())
            {
                var rejectedDocTypes = string.Join(", ", rejectedRequiredDocs.Select(d => d.DocumentType));
                throw new DomainException(400, "merchant.approval_blocked_rejected_documents",
                    $"Cannot approve merchant. The following required documents are rejected and must be re-uploaded: {rejectedDocTypes}");
            }
        }

        var checklist = await documentService.GetChecklistByMerchantIdAsync(merchantId, cancellationToken);
        var unverifiedRequiredDocs = checklist.Requirements
            .Where(r => r.IsMandatory && r.ExistingDocument?.Status != MerchantDocumentStatus.Verified)
            .ToList();
        if (unverifiedRequiredDocs.Count > 0)
        {
            var documentTypes = string.Join(", ", unverifiedRequiredDocs.Select(r => r.DocumentType));
            throw new DomainException(400, "merchant.approval_blocked_unverified_documents",
                $"Cannot approve merchant until all required documents are verified: {documentTypes}");
        }

        var oldStatus = merchant.Status;
        var newStatus = MerchantStatus.Active;
        var reason = string.IsNullOrWhiteSpace(request?.Reason)
            ? (oldStatus == MerchantStatus.Rejected ? "Compliance re-approved merchant application after previous rejection." : "Compliance and KYB verification approved.")
            : request.Reason.Trim();
        var now = DateTime.UtcNow;

        merchant.Status = newStatus;
        merchant.ActivatedAtUtc ??= now;
        merchant.UpdatedAtUtc = now;

        var activeApp = merchant.Applications.OrderByDescending(a => a.CreatedAtUtc).FirstOrDefault();
        if (activeApp != null)
        {
            activeApp.Status = MerchantApplicationStatus.Approved;
            activeApp.DecisionReason = reason;
            activeApp.DecidedAtUtc = now;
            activeApp.UpdatedAtUtc = now;
        }

        dbContext.MerchantStatusHistories.Add(new MerchantStatusHistory
        {
            MerchantId = merchant.Id,
            OldStatus = oldStatus.ToString(),
            NewStatus = newStatus.ToString(),
            Reason = reason,
            Notes = $"{(oldStatus == MerchantStatus.Rejected ? "Re-approved" : "Approved")} by compliance officer {reviewerEmail ?? reviewerUserId.ToString()}"
        });

        dbContext.MerchantAuditLogs.Add(new MerchantAuditLog
        {
            MerchantId = merchant.Id,
            ActorUserId = reviewerUserId == Guid.Empty ? null : reviewerUserId,
            ActorEmail = reviewerEmail ?? string.Empty,
            ActionType = "MerchantApplicationApproved",
            FieldName = "Status",
            OldValue = oldStatus.ToString(),
            NewValue = newStatus.ToString(),
            IpAddress = ipAddress,
            Reason = reason
        });

        await dbContext.SaveChangesAsync(cancellationToken);

        return new AdminMerchantDecisionResultDto(
            merchant.Id,
            oldStatus,
            newStatus,
            reason,
            now,
            reviewerEmail);
    }

    public async Task<AdminMerchantDecisionResultDto> RejectApplicationAsync(
        Guid merchantId,
        AdminReviewDecisionRequest request,
        Guid reviewerUserId,
        string? reviewerEmail,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            throw new DomainException(400, "decision.reason_required", "A specific reason is mandatory when rejecting a merchant application.");
        }

        var merchant = await dbContext.Merchants
            .Include(m => m.Applications)
            .FirstOrDefaultAsync(m => m.Id == merchantId, cancellationToken)
            ?? throw new DomainException(404, "merchant.not_found", "Merchant not found.");

        if (merchant.Status == MerchantStatus.Approved ||
            merchant.Status == MerchantStatus.Active ||
            merchant.Status == MerchantStatus.Closed ||
            merchant.Status == MerchantStatus.Rejected)
        {
            throw new DomainException(400, "merchant.invalid_transition",
                $"Cannot reject merchant currently in '{merchant.Status}' status.");
        }

        var oldStatus = merchant.Status;
        var newStatus = MerchantStatus.Rejected;
        var reason = request.Reason.Trim();
        var now = DateTime.UtcNow;

        merchant.Status = newStatus;
        merchant.UpdatedAtUtc = now;

        var activeApp = merchant.Applications.OrderByDescending(a => a.CreatedAtUtc).FirstOrDefault();
        if (activeApp != null)
        {
            activeApp.Status = MerchantApplicationStatus.Rejected;
            activeApp.DecisionReason = reason;
            activeApp.DecidedAtUtc = now;
            activeApp.UpdatedAtUtc = now;
        }

        dbContext.MerchantStatusHistories.Add(new MerchantStatusHistory
        {
            MerchantId = merchant.Id,
            OldStatus = oldStatus.ToString(),
            NewStatus = newStatus.ToString(),
            Reason = reason,
            Notes = $"Rejected by compliance officer {reviewerEmail ?? reviewerUserId.ToString()}"
        });

        dbContext.MerchantAuditLogs.Add(new MerchantAuditLog
        {
            MerchantId = merchant.Id,
            ActorUserId = reviewerUserId == Guid.Empty ? null : reviewerUserId,
            ActorEmail = reviewerEmail ?? string.Empty,
            ActionType = "MerchantApplicationRejected",
            FieldName = "Status",
            OldValue = oldStatus.ToString(),
            NewValue = newStatus.ToString(),
            IpAddress = ipAddress,
            Reason = reason
        });

        await dbContext.SaveChangesAsync(cancellationToken);

        return new AdminMerchantDecisionResultDto(
            merchant.Id,
            oldStatus,
            newStatus,
            reason,
            now,
            reviewerEmail);
    }

    // ==========================================
    // Internal Cryptographic Helpers for Signed URLs
    // ==========================================
    private static string ComputeHmacSha256(string data, string key)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(key));
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(data));
        return Convert.ToBase64String(hash);
    }

    private static (bool IsValid, Guid MerchantId, Guid DocumentId, Guid? ActorId) ValidateToken(string token, string secret)
    {
        try
        {
            var padded = token.Replace("-", "+").Replace("_", "/");
            switch (padded.Length % 4)
            {
                case 2: padded += "=="; break;
                case 3: padded += "="; break;
            }

            var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(padded));
            var parts = decoded.Split('|');
            if (parts.Length != 2) return (false, Guid.Empty, Guid.Empty, null);

            var rawPayload = parts[0];
            var expectedSignature = parts[1];

            var computedSignature = ComputeHmacSha256(rawPayload, secret);
            if (!CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(expectedSignature),
                Encoding.UTF8.GetBytes(computedSignature)))
            {
                return (false, Guid.Empty, Guid.Empty, null);
            }

            // Payload: merchantId:documentId:actorId:expiresUnix:nonce
            var payloadSegments = rawPayload.Split(':');
            if (payloadSegments.Length < 5) return (false, Guid.Empty, Guid.Empty, null);

            var merchantId = Guid.Parse(payloadSegments[0]);
            var documentId = Guid.Parse(payloadSegments[1]);
            Guid.TryParse(payloadSegments[2], out var actorId);
            var expiresUnix = long.Parse(payloadSegments[3]);

            if (DateTimeOffset.UtcNow.ToUnixTimeSeconds() > expiresUnix)
            {
                return (false, Guid.Empty, Guid.Empty, null); // Expired
            }

            return (true, merchantId, documentId, actorId == Guid.Empty ? null : actorId);
        }
        catch
        {
            return (false, Guid.Empty, Guid.Empty, null);
        }
    }

    private static string? ExtractTin(string? metadataJson)
    {
        if (string.IsNullOrWhiteSpace(metadataJson)) return null;
        try
        {
            using var doc = JsonDocument.Parse(metadataJson);
            if (doc.RootElement.TryGetProperty("tin", out var tinProp))
            {
                return tinProp.GetString();
            }
        }
        catch { }
        return null;
    }

    // ==========================================
    // Phase 2 A: Merchant Users (Staff view)
    // ==========================================
    public async Task<IReadOnlyList<AdminStaffMerchantUserDto>> GetMerchantUsersAsync(
        Guid merchantId,
        CancellationToken cancellationToken = default)
    {
        var merchant = await dbContext.Merchants
            .AsNoTracking()
            .Include(m => m.Users)
            .FirstOrDefaultAsync(m => m.Id == merchantId, cancellationToken);

        if (merchant == null)
        {
            throw new DomainException(404, "merchant.not_found", $"Merchant with ID '{merchantId}' was not found.");
        }

        return merchant.Users
            .OrderByDescending(u => u.CreatedAtUtc)
            .Select(u => new AdminStaffMerchantUserDto(
                u.Id,
                merchantId,
                u.FullName,
                u.Role.ToString(),
                u.Status.ToString(),
                DataMaskingHelper.MaskEmail(u.Email),
                DataMaskingHelper.MaskPhone(u.Phone)))
            .ToList();
    }

    // ==========================================
    // Phase 2 E: Merchant Lifecycle Actions
    // ==========================================
    public async Task<AdminMerchantDecisionResultDto> SuspendMerchantAsync(
        Guid merchantId,
        AdminReviewDecisionRequest? request,
        Guid reviewerUserId,
        string? reviewerEmail,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var merchant = await dbContext.Merchants
            .FirstOrDefaultAsync(m => m.Id == merchantId, cancellationToken)
            ?? throw new DomainException(404, "merchant.not_found", $"Merchant with ID '{merchantId}' was not found.");

        if (merchant.Status == MerchantStatus.Suspended ||
            merchant.Status == MerchantStatus.Closed ||
            merchant.Status == MerchantStatus.Draft)
        {
            throw new DomainException(400, "merchant.invalid_transition",
                $"Cannot suspend merchant currently in '{merchant.Status}' status.");
        }

        var oldStatus = merchant.Status;
        var newStatus = MerchantStatus.Suspended;
        var reason = string.IsNullOrWhiteSpace(request?.Reason)
            ? "Merchant account suspended by compliance staff."
            : request.Reason.Trim();
        var now = DateTime.UtcNow;

        merchant.Status = newStatus;
        merchant.SuspendedAtUtc = now;
        merchant.UpdatedAtUtc = now;

        dbContext.MerchantStatusHistories.Add(new MerchantStatusHistory
        {
            MerchantId = merchant.Id,
            OldStatus = oldStatus.ToString(),
            NewStatus = newStatus.ToString(),
            ChangedBy = reviewerUserId,
            Reason = reason,
            Notes = $"Suspended by staff {reviewerEmail ?? reviewerUserId.ToString()}"
        });

        dbContext.MerchantAuditLogs.Add(new MerchantAuditLog
        {
            MerchantId = merchant.Id,
            ActorUserId = reviewerUserId == Guid.Empty ? null : reviewerUserId,
            ActorEmail = reviewerEmail ?? string.Empty,
            ActionType = "MerchantSuspended",
            FieldName = "Status",
            OldValue = oldStatus.ToString(),
            NewValue = newStatus.ToString(),
            IpAddress = ipAddress,
            Reason = reason
        });

        await dbContext.SaveChangesAsync(cancellationToken);

        return new AdminMerchantDecisionResultDto(
            merchant.Id,
            oldStatus,
            newStatus,
            reason,
            now,
            reviewerEmail);
    }

    public async Task<AdminMerchantDecisionResultDto> ReinstateMerchantAsync(
        Guid merchantId,
        AdminReviewDecisionRequest? request,
        Guid reviewerUserId,
        string? reviewerEmail,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var merchant = await dbContext.Merchants
            .FirstOrDefaultAsync(m => m.Id == merchantId, cancellationToken)
            ?? throw new DomainException(404, "merchant.not_found", $"Merchant with ID '{merchantId}' was not found.");

        if (merchant.Status != MerchantStatus.Suspended && merchant.Status != MerchantStatus.Restricted)
        {
            throw new DomainException(400, "merchant.invalid_transition",
                $"Cannot reinstate merchant currently in '{merchant.Status}' status. Merchant must be 'Suspended' or 'Restricted'.");
        }

        var oldStatus = merchant.Status;
        var newStatus = MerchantStatus.Active;
        var reason = string.IsNullOrWhiteSpace(request?.Reason)
            ? "Merchant account reinstated to active status by compliance staff."
            : request.Reason.Trim();
        var now = DateTime.UtcNow;

        merchant.Status = newStatus;
        merchant.SuspendedAtUtc = null;
        merchant.UpdatedAtUtc = now;

        dbContext.MerchantStatusHistories.Add(new MerchantStatusHistory
        {
            MerchantId = merchant.Id,
            OldStatus = oldStatus.ToString(),
            NewStatus = newStatus.ToString(),
            ChangedBy = reviewerUserId,
            Reason = reason,
            Notes = $"Reinstated to active status by staff {reviewerEmail ?? reviewerUserId.ToString()}"
        });

        dbContext.MerchantAuditLogs.Add(new MerchantAuditLog
        {
            MerchantId = merchant.Id,
            ActorUserId = reviewerUserId == Guid.Empty ? null : reviewerUserId,
            ActorEmail = reviewerEmail ?? string.Empty,
            ActionType = "MerchantReinstated",
            FieldName = "Status",
            OldValue = oldStatus.ToString(),
            NewValue = newStatus.ToString(),
            IpAddress = ipAddress,
            Reason = reason
        });

        await dbContext.SaveChangesAsync(cancellationToken);

        return new AdminMerchantDecisionResultDto(
            merchant.Id,
            oldStatus,
            newStatus,
            reason,
            now,
            reviewerEmail);
    }

    public async Task<AdminMerchantDecisionResultDto> RestrictMerchantAsync(
        Guid merchantId,
        AdminReviewDecisionRequest? request,
        Guid reviewerUserId,
        string? reviewerEmail,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var merchant = await dbContext.Merchants
            .FirstOrDefaultAsync(m => m.Id == merchantId, cancellationToken)
            ?? throw new DomainException(404, "merchant.not_found", $"Merchant with ID '{merchantId}' was not found.");

        if (merchant.Status != MerchantStatus.Active && merchant.Status != MerchantStatus.Approved)
        {
            throw new DomainException(400, "merchant.invalid_transition",
                $"Cannot restrict merchant currently in '{merchant.Status}' status. Merchant must be in active status.");
        }

        var oldStatus = merchant.Status;
        var newStatus = MerchantStatus.Restricted;
        var reason = string.IsNullOrWhiteSpace(request?.Reason)
            ? "Merchant operational capabilities restricted by compliance staff."
            : request.Reason.Trim();
        var now = DateTime.UtcNow;

        merchant.Status = newStatus;
        merchant.UpdatedAtUtc = now;

        dbContext.MerchantStatusHistories.Add(new MerchantStatusHistory
        {
            MerchantId = merchant.Id,
            OldStatus = oldStatus.ToString(),
            NewStatus = newStatus.ToString(),
            ChangedBy = reviewerUserId,
            Reason = reason,
            Notes = $"Restricted by staff {reviewerEmail ?? reviewerUserId.ToString()}"
        });

        dbContext.MerchantAuditLogs.Add(new MerchantAuditLog
        {
            MerchantId = merchant.Id,
            ActorUserId = reviewerUserId == Guid.Empty ? null : reviewerUserId,
            ActorEmail = reviewerEmail ?? string.Empty,
            ActionType = "MerchantRestricted",
            FieldName = "Status",
            OldValue = oldStatus.ToString(),
            NewValue = newStatus.ToString(),
            IpAddress = ipAddress,
            Reason = reason
        });

        await dbContext.SaveChangesAsync(cancellationToken);

        return new AdminMerchantDecisionResultDto(
            merchant.Id,
            oldStatus,
            newStatus,
            reason,
            now,
            reviewerEmail);
    }

    public async Task<AdminMerchantDecisionResultDto> CloseMerchantAsync(
        Guid merchantId,
        AdminReviewDecisionRequest? request,
        Guid reviewerUserId,
        string? reviewerEmail,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var merchant = await dbContext.Merchants
            .FirstOrDefaultAsync(m => m.Id == merchantId, cancellationToken)
            ?? throw new DomainException(404, "merchant.not_found", $"Merchant with ID '{merchantId}' was not found.");

        if (merchant.Status == MerchantStatus.Closed)
        {
            throw new DomainException(400, "merchant.invalid_transition",
                "Cannot close merchant currently in 'Closed' status.");
        }

        var oldStatus = merchant.Status;
        var newStatus = MerchantStatus.Closed;
        var reason = string.IsNullOrWhiteSpace(request?.Reason)
            ? "Merchant account permanently closed by staff."
            : request.Reason.Trim();
        var now = DateTime.UtcNow;

        merchant.Status = newStatus;
        merchant.ClosedAtUtc = now;
        merchant.UpdatedAtUtc = now;

        dbContext.MerchantStatusHistories.Add(new MerchantStatusHistory
        {
            MerchantId = merchant.Id,
            OldStatus = oldStatus.ToString(),
            NewStatus = newStatus.ToString(),
            ChangedBy = reviewerUserId,
            Reason = reason,
            Notes = $"Permanently closed by staff {reviewerEmail ?? reviewerUserId.ToString()}"
        });

        dbContext.MerchantAuditLogs.Add(new MerchantAuditLog
        {
            MerchantId = merchant.Id,
            ActorUserId = reviewerUserId == Guid.Empty ? null : reviewerUserId,
            ActorEmail = reviewerEmail ?? string.Empty,
            ActionType = "MerchantClosed",
            FieldName = "Status",
            OldValue = oldStatus.ToString(),
            NewValue = newStatus.ToString(),
            IpAddress = ipAddress,
            Reason = reason
        });

        await dbContext.SaveChangesAsync(cancellationToken);

        return new AdminMerchantDecisionResultDto(
            merchant.Id,
            oldStatus,
            newStatus,
            reason,
            now,
            reviewerEmail);
    }

    // ==========================================
    // Phase 3: Internal Contracts
    // ==========================================
    public async Task<InternalMerchantCountsDto> GetInternalMetricsAsync(CancellationToken cancellationToken = default)
    {
        var activeCount = await dbContext.Merchants
            .CountAsync(m => m.Status == MerchantStatus.Active || m.Status == MerchantStatus.Approved, cancellationToken);

        var pendingReviews = await dbContext.Merchants
            .CountAsync(m => m.Status == MerchantStatus.UnderReview || m.Status == MerchantStatus.Submitted, cancellationToken);

        var pendingApprovals = await dbContext.MerchantApplications
            .CountAsync(a => a.Status == MerchantApplicationStatus.UnderReview || a.Status == MerchantApplicationStatus.Submitted, cancellationToken);

        return new InternalMerchantCountsDto(
            DateTime.UtcNow,
            "database",
            activeCount,
            pendingReviews,
            pendingApprovals > 0 ? pendingApprovals : pendingReviews);
    }

    public async Task<InternalOperationResultDto> UpdateStatusInternalAsync(
        Guid merchantId,
        InternalUpdateMerchantStatusRequest request,
        CancellationToken cancellationToken = default)
    {
        var targetStatus = request.Status?.Trim();
        var action = request.Action?.Trim().ToLowerInvariant();
        var isSuspend = string.Equals(targetStatus, "Suspended", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(action, "suspend") || string.Equals(action, "merchant.suspend");
        var isReinstate = string.Equals(targetStatus, "Active", StringComparison.OrdinalIgnoreCase) ||
                          string.Equals(action, "reinstate") || string.Equals(action, "merchant.reinstate");

        AdminMerchantDecisionResultDto result;
        var decisionReq = new AdminReviewDecisionRequest(request.Reason ?? "Updated via internal approval execution.");
        var changedBy = request.ChangedBy ?? Guid.Empty;

        if (isSuspend)
        {
            result = await SuspendMerchantAsync(merchantId, decisionReq, changedBy, request.ReviewerEmail, null, cancellationToken);
        }
        else if (isReinstate)
        {
            result = await ReinstateMerchantAsync(merchantId, decisionReq, changedBy, request.ReviewerEmail, null, cancellationToken);
        }
        else if (Enum.TryParse<MerchantStatus>(targetStatus, true, out var parsedStatus))
        {
            if (parsedStatus == MerchantStatus.Suspended)
                result = await SuspendMerchantAsync(merchantId, decisionReq, changedBy, request.ReviewerEmail, null, cancellationToken);
            else if (parsedStatus == MerchantStatus.Active)
                result = await ReinstateMerchantAsync(merchantId, decisionReq, changedBy, request.ReviewerEmail, null, cancellationToken);
            else if (parsedStatus == MerchantStatus.Restricted)
                result = await RestrictMerchantAsync(merchantId, decisionReq, changedBy, request.ReviewerEmail, null, cancellationToken);
            else if (parsedStatus == MerchantStatus.Closed)
                result = await CloseMerchantAsync(merchantId, decisionReq, changedBy, request.ReviewerEmail, null, cancellationToken);
            else
                throw new DomainException(400, "merchant.invalid_transition", $"Unsupported target status transition to '{targetStatus}'.");
        }
        else
        {
            throw new DomainException(400, "merchant.invalid_status", $"Unknown status transition '{targetStatus ?? action}'.");
        }

        var merchant = await dbContext.Merchants.AsNoTracking().FirstAsync(m => m.Id == merchantId, cancellationToken);
        var ownerVersion = (merchant.UpdatedAtUtc?.Ticks ?? DateTime.UtcNow.Ticks).ToString();
        return new InternalOperationResultDto(merchantId, result.NewStatus.ToString(), ownerVersion, result);
    }

    public async Task<InternalOperationResultDto> UpdateSettingsInternalAsync(
        Guid merchantId,
        InternalUpdateMerchantSettingsRequest request,
        CancellationToken cancellationToken = default)
    {
        const decimal PlatformMaxPerTxnEtb = 5_000_000.00m;
        const decimal PlatformMaxDailyLimitEtb = 20_000_000.00m;

        if (request.MaxPerTransaction <= 0)
        {
            throw new DomainException(400, "merchant_settings.invalid_max_per_txn", "Per-transaction maximum must be greater than zero.");
        }
        if (request.MaxPerTransaction > PlatformMaxPerTxnEtb)
        {
            throw new DomainException(400, "merchant_settings.exceeds_platform_max", $"Per-transaction maximum cannot exceed {PlatformMaxPerTxnEtb:N2} ETB.");
        }
        if (request.DailyLimit < request.MaxPerTransaction)
        {
            throw new DomainException(400, "merchant_settings.invalid_daily_limit", "Daily limit cannot be less than per-transaction maximum.");
        }
        if (request.DailyLimit > PlatformMaxDailyLimitEtb)
        {
            throw new DomainException(400, "merchant_settings.daily_limit_exceeds_platform_max", $"Daily limit cannot exceed {PlatformMaxDailyLimitEtb:N2} ETB.");
        }

        var merchant = await dbContext.Merchants.FirstOrDefaultAsync(m => m.Id == merchantId, cancellationToken)
            ?? throw new DomainException(404, "merchant.not_found", $"Merchant with ID '{merchantId}' was not found.");

        var now = DateTime.UtcNow;
        var currency = request.AllowedCurrencies?.FirstOrDefault() ?? merchant.DefaultCurrency ?? "ETB";

        // Update / add PerTxn limit
        var perTxnLimit = await dbContext.MerchantLimits
            .FirstOrDefaultAsync(l => l.MerchantId == merchantId && l.LimitType == MerchantLimitType.PerTxn, cancellationToken);
        if (perTxnLimit == null)
        {
            perTxnLimit = new MerchantLimit
            {
                MerchantId = merchantId,
                LimitType = MerchantLimitType.PerTxn,
                Currency = currency,
                Amount = (long)(request.MaxPerTransaction * 100),
                ApprovedAtUtc = now,
                OverrideReason = request.Reason
            };
            dbContext.MerchantLimits.Add(perTxnLimit);
        }
        else
        {
            perTxnLimit.Amount = (long)(request.MaxPerTransaction * 100);
            perTxnLimit.Currency = currency;
            perTxnLimit.ApprovedAtUtc = now;
            perTxnLimit.OverrideReason = request.Reason;
            perTxnLimit.UpdatedAtUtc = now;
        }

        // Update / add Daily limit
        var dailyLimit = await dbContext.MerchantLimits
            .FirstOrDefaultAsync(l => l.MerchantId == merchantId && l.LimitType == MerchantLimitType.Daily, cancellationToken);
        if (dailyLimit == null)
        {
            dailyLimit = new MerchantLimit
            {
                MerchantId = merchantId,
                LimitType = MerchantLimitType.Daily,
                Currency = currency,
                Amount = (long)(request.DailyLimit * 100),
                ApprovedAtUtc = now,
                OverrideReason = request.Reason
            };
            dbContext.MerchantLimits.Add(dailyLimit);
        }
        else
        {
            dailyLimit.Amount = (long)(request.DailyLimit * 100);
            dailyLimit.Currency = currency;
            dailyLimit.ApprovedAtUtc = now;
            dailyLimit.OverrideReason = request.Reason;
            dailyLimit.UpdatedAtUtc = now;
        }

        // Update Merchant MetadataJson
        var rootNode = System.Text.Json.Nodes.JsonNode.Parse(string.IsNullOrWhiteSpace(merchant.MetadataJson) ? "{}" : merchant.MetadataJson)?.AsObject() ?? new System.Text.Json.Nodes.JsonObject();
        rootNode["settings"] = JsonSerializer.SerializeToNode(new
        {
            version = request.Version ?? 1,
            maxPerTransaction = request.MaxPerTransaction,
            dailyLimit = request.DailyLimit,
            allowedCurrencies = request.AllowedCurrencies,
            enabledPaymentMethods = request.EnabledPaymentMethods,
            feePlanCode = request.FeePlanCode,
            feePlanName = request.FeePlanName,
            updatedAtUtc = now
        });
        merchant.MetadataJson = rootNode.ToJsonString();
        merchant.UpdatedAtUtc = now;

        // Audit
        dbContext.MerchantAuditLogs.Add(new MerchantAuditLog
        {
            MerchantId = merchantId,
            ActionType = "MerchantSettingsLimitIncreased",
            FieldName = "Limits",
            OldValue = null,
            NewValue = $"MaxPerTxn: {request.MaxPerTransaction}, Daily: {request.DailyLimit}",
            Reason = request.Reason ?? "Merchant limits increased via admin dual approval."
        });

        await dbContext.SaveChangesAsync(cancellationToken);
        var ownerVersion = (merchant.UpdatedAtUtc?.Ticks ?? now.Ticks).ToString();
        return new InternalOperationResultDto(merchantId, "applied", ownerVersion, new
        {
            merchantId,
            version = request.Version ?? 1,
            maxPerTransaction = request.MaxPerTransaction,
            dailyLimit = request.DailyLimit
        });
    }

    public async Task<InternalOperationResultDto> ChangeSettlementAccountInternalAsync(
        Guid merchantId,
        InternalChangeSettlementAccountRequest request,
        CancellationToken cancellationToken = default)
    {
        var providerCode = request.EffectiveProviderCode;
        var accountNumber = System.Text.RegularExpressions.Regex.Replace(request.AccountNumber ?? string.Empty, @"\s+", " ").Trim();
        var accountHolderName = request.AccountHolderName?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(providerCode) || providerCode.Length < 2)
            throw new DomainException(400, "settlement_account.provider_required", "A payment provider must be selected.");
        if (accountNumber.Length < 4 || accountNumber.Length > 34)
            throw new DomainException(400, "settlement_account.account_number_invalid", "Bank account number must be between 4 and 34 characters.");
        if (!System.Text.RegularExpressions.Regex.IsMatch(accountNumber, @"^[0-9 ]+$"))
            throw new DomainException(400, "settlement_account.account_number_invalid", "Bank account number may only contain digits and spaces.");
        if (accountHolderName.Length < 2)
            throw new DomainException(400, "settlement_account.account_holder_required", "Account holder name must match the commercial bank records.");
        if (System.Text.RegularExpressions.Regex.IsMatch(accountHolderName, @"\d"))
            throw new DomainException(400, "settlement_account.account_holder_invalid", "Account holder name cannot contain numbers.");

        var merchant = await dbContext.Merchants.FirstOrDefaultAsync(m => m.Id == merchantId, cancellationToken)
            ?? throw new DomainException(404, "merchant.not_found", $"Merchant with ID '{merchantId}' was not found.");

        var now = DateTime.UtcNow;
        var account = await dbContext.SettlementAccounts.FirstOrDefaultAsync(a => a.MerchantId == merchantId, cancellationToken);
        var holdExpiry = now.AddHours(24);

        if (account == null)
        {
            account = new SettlementAccount
            {
                MerchantId = merchantId,
                ProviderCode = providerCode,
                AccountNumber = accountNumber,
                AccountHolderName = accountHolderName,
                Currency = request.Currency ?? merchant.SettlementCurrency ?? "ETB",
                Status = SettlementAccountStatus.PendingVerification,
                VerificationHoldExpiresAtUtc = holdExpiry,
                ChangedByUserId = request.ChangedByUserId
            };
            dbContext.SettlementAccounts.Add(account);

            dbContext.MerchantAuditLogs.Add(new MerchantAuditLog
            {
                MerchantId = merchantId,
                ActorUserId = request.ChangedByUserId,
                ActionType = "SettlementAccountCreated",
                FieldName = "SettlementAccount",
                NewValue = $"{providerCode} ({DataMaskingHelper.MaskAccountNumber(accountNumber)})",
                Reason = request.Reason ?? "Initial settlement account set via admin approval; 24h verification hold active."
            });
        }
        else
        {
            var oldDesc = $"{account.ProviderCode} ({DataMaskingHelper.MaskAccountNumber(account.AccountNumber)})";
            var newDesc = $"{providerCode} ({DataMaskingHelper.MaskAccountNumber(accountNumber)})";

            account.ProviderCode = providerCode;
            account.AccountNumber = accountNumber;
            account.AccountHolderName = accountHolderName;
            if (!string.IsNullOrWhiteSpace(request.Currency)) account.Currency = request.Currency;
            account.Status = SettlementAccountStatus.PendingVerification;
            account.VerifiedAtUtc = null;
            account.VerificationHoldExpiresAtUtc = holdExpiry;
            account.ChangedByUserId = request.ChangedByUserId;
            account.UpdatedAtUtc = now;

            dbContext.MerchantAuditLogs.Add(new MerchantAuditLog
            {
                MerchantId = merchantId,
                ActorUserId = request.ChangedByUserId,
                ActionType = "SettlementAccountUpdated",
                FieldName = "SettlementAccount",
                OldValue = oldDesc,
                NewValue = newDesc,
                Reason = request.Reason ?? "Bank details changed via admin approval; 24h verification hold applied."
            });
        }

        merchant.UpdatedAtUtc = now;
        await dbContext.SaveChangesAsync(cancellationToken);

        var ownerVersion = (merchant.UpdatedAtUtc?.Ticks ?? now.Ticks).ToString();
        return new InternalOperationResultDto(merchantId, "applied", ownerVersion, new
        {
            account.Id,
            account.MerchantId,
            account.ProviderCode,
            BankName = account.ProviderCode,
            account.AccountNumber,
            account.AccountHolderName,
            account.Currency,
            Status = account.Status.ToString(),
            account.VerificationHoldExpiresAtUtc
        });
    }

    private async Task<bool> IsDocumentRequiredAsync(
        Guid merchantId,
        string documentType,
        CancellationToken cancellationToken)
    {
        try
        {
            var checklist = await documentService.GetChecklistByMerchantIdAsync(merchantId, cancellationToken);
            var req = checklist.Requirements.FirstOrDefault(r =>
                DocumentTypesMatch(r.DocumentType, documentType) ||
                DocumentTypesMatch(r.Title, documentType));

            if (req != null)
            {
                return req.IsMandatory;
            }

            if (checklist.AdditionalDocuments.Any(d => DocumentTypesMatch(d.DocumentType, documentType)))
            {
                return false;
            }
        }
        catch
        {
            // Fallback to standard core mandatory documents if checklist retrieval fails
        }

        return IsCoreRequiredDocument(documentType);
    }

    private static bool DocumentTypesMatch(string? first, string? second)
    {
        if (string.IsNullOrWhiteSpace(first) || string.IsNullOrWhiteSpace(second)) return false;
        var a = NormalizeDocumentType(first);
        var b = NormalizeDocumentType(second);
        if (a == b) return true;

        return (a is "tradelicense" or "businesslicense") && (b is "tradelicense" or "businesslicense") ||
               (a is "commercialregistration" or "memorandum") && (b is "commercialregistration" or "memorandum") ||
               (a is "tin" or "tincertificate" or "taxidentificationnumber") && (b is "tin" or "tincertificate" or "taxidentificationnumber");
    }

    private static string NormalizeDocumentType(string value) =>
        new(value.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    private static bool IsCoreRequiredDocument(string documentType) =>
        DocumentTypesMatch(documentType, MerchantDocumentTypes.TinCertificate) ||
        DocumentTypesMatch(documentType, MerchantDocumentTypes.BusinessLicense) ||
        DocumentTypesMatch(documentType, MerchantDocumentTypes.CommercialRegistration);
}
