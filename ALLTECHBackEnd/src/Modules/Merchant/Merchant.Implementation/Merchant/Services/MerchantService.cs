using AllTech.Shared.Security;
using Microsoft.Extensions.Caching.Memory;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using AllTech.Merchants.Implementation.DTOs;
using AllTech.Merchants.Implementation.HttpClients;
using AllTech.Merchants.Implementation.Interfaces;
using AllTech.Merchants.Infrastructure.DataContexts;
using AllTech.Merchants.Infrastructure.Enums;
using AllTech.Merchants.Infrastructure.Models;
using AllTech.Merchants.Infrastructure.Storage;
using AllTech.Shared.Exceptions;
using AllTech.Shared.Http;

namespace AllTech.Merchants.Implementation.Services;

public class MerchantService(
    MerchantDbContext dbContext,
    IIdentityApiClient identityApiClient,
    IFileStorageService fileStorageService,
    IHttpClientFactory? httpClientFactory = null,
    IPaymentApiClient? paymentApiClient = null,
    Microsoft.Extensions.Caching.Memory.IMemoryCache? memoryCache = null,
    MerchantRegistrationEventHub? registrationEventHub = null) : IMerchantService
{
    public async Task<IReadOnlyList<MerchantDto>> ListAsync(CancellationToken cancellationToken = default)
        => await ListAsync(null, cancellationToken);

    public async Task<IReadOnlyList<MerchantDto>> ListAsync(Guid? userId, CancellationToken cancellationToken = default)
    {
        var query = dbContext.Merchants.AsNoTracking();

        if (userId.HasValue && userId.Value != Guid.Empty)
        {
            var userMerchantIds = await dbContext.MerchantUsers
                .AsNoTracking()
                .Where(mu => mu.UserId == userId.Value)
                .Select(mu => mu.MerchantId)
                .ToListAsync(cancellationToken);

            query = query.Where(m => userMerchantIds.Contains(m.Id));
        }

        return await query
            .OrderByDescending(m => m.CreatedAtUtc)
            .Select(m => new MerchantDto(
                m.Id,
                m.LegalName ?? m.Name,
                m.TradingName,
                null,
                m.Status,
                m.SupportPhone,
                m.SupportEmail,
                m.OrganizationId,
                null,
                false,
                m.LegalEntityType,
                m.RegistrationNumber,
                m.BusinessSector,
                m.PhysicalAddress,
                m.Website))
            .ToListAsync(cancellationToken);
    }

    public async Task<MerchantDto?> GetCurrentAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var merchantId = await ResolveMerchantIdForUserAsync(userId, cancellationToken);
        if (!merchantId.HasValue)
        {
            return null;
        }

        var merchant = await dbContext.Merchants
            .AsNoTracking()
            .FirstOrDefaultAsync(m => m.Id == merchantId.Value, cancellationToken);

        return merchant is null ? null : await MapToDtoAsync(merchant, false, cancellationToken);
    }

    /// <summary>
    /// Retrieves merchant business profile details (legal entity structure, legal name, trade name, TIN, registration number, business sector, contact, address, website) by merchant ID.
    /// </summary>
    public async Task<MerchantDetailDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var merchant = await dbContext.Merchants
            .AsNoTracking()
            .FirstOrDefaultAsync(m => m.Id == id, cancellationToken);

        if (merchant is null)
        {
            return null;
        }

        string? tin = null;
        try
        {
            using var doc = JsonDocument.Parse(merchant.MetadataJson);
            if (doc.RootElement.TryGetProperty("tin", out var tinProp))
            {
                tin = tinProp.GetString();
            }
        }
        catch { }

        return new MerchantDetailDto(
            merchant.Id,
            merchant.LegalEntityType.ToString(),
            merchant.LegalName ?? merchant.Name,
            merchant.TradingName,
            tin,
            merchant.RegistrationNumber,
            merchant.BusinessSector,
            merchant.SupportEmail,
            merchant.SupportPhone,
            merchant.PhysicalAddress,
            merchant.Website,
            merchant.Status.ToString());
    }

    public async Task<MerchantDto> ApplyAsync(
        ApplyMerchantRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.BusinessName) && string.IsNullOrWhiteSpace(request.LegalName))
        {
            throw new DomainException(400, "merchant.business_name_required", "Business name or legal entity name is required.");
        }
        if (string.IsNullOrWhiteSpace(request.FullName))
        {
            throw new DomainException(400, "merchant.contact_name_required", "Contact person name is required.");
        }
        if (string.IsNullOrWhiteSpace(request.Phone))
        {
            throw new DomainException(400, "merchant.phone_required", "Phone number is required.");
        }
        if (string.IsNullOrWhiteSpace(request.Password))
        {
            throw new DomainException(400, "merchant.password_required", "Password is required.");
        }

        var legalName = string.IsNullOrWhiteSpace(request.LegalName)
            ? request.BusinessName.Trim()
            : request.LegalName.Trim();

        var tradeName = string.IsNullOrWhiteSpace(request.TradeName)
            ? (string.IsNullOrWhiteSpace(request.BusinessName) ? legalName : request.BusinessName.Trim())
            : request.TradeName.Trim();

        var fullName = request.FullName.Trim();
        var phone = DataMaskingHelper.DecodeBase64OrPlain(request.Phone).Trim();
        var email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim().ToLowerInvariant();
        var registrationNumber = string.IsNullOrWhiteSpace(request.RegistrationNumber) ? null : request.RegistrationNumber.Trim();
        var businessSector = string.IsNullOrWhiteSpace(request.BusinessSector) ? null : request.BusinessSector.Trim();
        var physicalAddress = string.IsNullOrWhiteSpace(request.PhysicalAddress) ? null : request.PhysicalAddress.Trim();

        // Idempotency: if this phone already applied for the same business, return the existing
        // merchant instead of raising a duplicate-name conflict when the form is re-submitted.
        var existingMerchantId = await dbContext.MerchantUsers
            .AsNoTracking()
            .Where(mu => mu.Phone == phone)
            .Select(mu => (Guid?)mu.MerchantId)
            .FirstOrDefaultAsync(cancellationToken);

        if (existingMerchantId.HasValue)
        {
            var existing = await dbContext.Merchants
                .AsNoTracking()
                .FirstOrDefaultAsync(m => m.Id == existingMerchantId.Value, cancellationToken);

            if (existing is not null &&
                (string.Equals(existing.Name, tradeName, StringComparison.OrdinalIgnoreCase) ||
                 (existing.LegalName != null && string.Equals(existing.LegalName, legalName, StringComparison.OrdinalIgnoreCase))))
            {
                return await MapToDtoAsync(existing, false, cancellationToken);
            }
        }

        // Validate organization name before any user is created, so an invalid request never
        // leaves an orphan Identity user behind (which later surfaces as a 409 on retry).
        if (request.RegisterOrganization && string.IsNullOrWhiteSpace(request.OrganizationName))
        {
            throw new DomainException(400, "merchant.organization_name_required", "Organization name is required when registering an organization.");
        }

        // Check if a submitted merchant with the same trade name or legal name exists.
        // Drafts do not reserve a business name; only submitted/active merchants block re-use.
        if (await dbContext.Merchants.AnyAsync(m =>
            m.Status != MerchantStatus.Draft &&
            (m.Name.ToLower() == tradeName.ToLower() ||
             (m.LegalName != null && m.LegalName.ToLower() == legalName.ToLower())), cancellationToken))
        {
            throw new DomainException(409, "merchant.name_exists", "A merchant with this business or legal name already exists.");
        }

        // Validate and enforce unique Tax Identification Number (TIN) if provided
        if (!string.IsNullOrWhiteSpace(request.Tin))
        {
            var rawTin = request.Tin.Trim();
            if (!Regex.IsMatch(rawTin, @"^\d{10}$"))
            {
                throw new DomainException(400, "merchant.tin_invalid", "Tax Identification Number (TIN) must be exactly 10 digits.");
            }

            if (await IsTinRegisteredAsync(rawTin, null, cancellationToken))
            {
                throw new DomainException(409, "merchant.tin_exists", "A merchant with this Tax Identification Number (TIN) already exists.");
            }
        }

        // 1. Create Identity User (supports base64 wire encoding if client sends it over HTTP, or plain; validates phone rules, password strength, creates user with Merchant Owner role)
        var password = DataMaskingHelper.DecodeBase64OrPlain(request.Password);
        var identityUser = await identityApiClient.RegisterMerchantUserAsync(
            phone,
            email,
            fullName,
            password,
            "Owner",
            cancellationToken);

        // 2. Organization Handling:
        Organization? organization = null;
        var joinedExistingOrganization = false;

        if (request.RegisterOrganization)
        {
            var orgName = request.OrganizationName!.Trim();
            var orgLegalName = string.IsNullOrWhiteSpace(request.OrganizationLegalName)
                ? orgName
                : request.OrganizationLegalName.Trim();

            var orgCountry = "ET";
            if (!string.IsNullOrWhiteSpace(request.OrganizationCountry))
            {
                var countryInput = request.OrganizationCountry.Trim();
                if (countryInput.Equals("Ethiopia", StringComparison.OrdinalIgnoreCase) || countryInput.Equals("ET", StringComparison.OrdinalIgnoreCase))
                {
                    orgCountry = "ET";
                }
                else if (countryInput.Length == 2)
                {
                    orgCountry = countryInput.ToUpperInvariant();
                }
                else
                {
                    orgCountry = countryInput.Length > 2 ? countryInput.Substring(0, 2).ToUpperInvariant() : "ET";
                }
            }

            organization = await dbContext.Organizations
                .FirstOrDefaultAsync(o => o.Name.ToLower() == orgName.ToLower(), cancellationToken);

            if (organization == null)
            {
                organization = new Organization
                {
                    Name = orgName,
                    LegalName = orgLegalName,
                    Status = OrganizationStatus.Active,
                    Country = orgCountry,
                    MetadataJson = "{}"
                };
                dbContext.Organizations.Add(organization);
            }
            else
            {
                joinedExistingOrganization = true;
            }
        }

        // 3. Status determination based on Draft flag:
        var targetStatus = request.IsDraft ? MerchantStatus.Draft : MerchantStatus.Submitted;
        var targetAppStatus = request.IsDraft ? MerchantApplicationStatus.Draft : MerchantApplicationStatus.Submitted;
        var submittedAt = request.IsDraft ? (DateTime?)null : DateTime.UtcNow;

        // 4. Create Merchant
        var merchant = new Merchant
        {
            OrganizationId = organization?.Id,
            Name = tradeName,
            LegalName = legalName,
            TradingName = tradeName,
            LegalEntityType = request.LegalEntityType,
            RegistrationNumber = registrationNumber,
            BusinessSector = businessSector,
            PhysicalAddress = physicalAddress,
            Status = targetStatus,
            RiskTier = MerchantRiskTier.Standard,
            DefaultCurrency = "ETB",
            Country = organization?.Country ?? "ET",
            SettlementCurrency = "ETB",
            SupportEmail = email,
            SupportPhone = null,
            ActivatedAtUtc = null,
            MetadataJson = JsonSerializer.Serialize(new
            {
                tin = request.Tin?.Trim(),
                registrationNumber,
                businessSector,
                physicalAddress
            })
        };
        dbContext.Merchants.Add(merchant);

        // Ensure the phone is not already used by another merchant user
        var existingMerchantUser = await dbContext.MerchantUsers
            .AsNoTracking()
            .FirstOrDefaultAsync(mu => mu.Phone == phone, cancellationToken);
        if (existingMerchantUser != null)
        {
            throw new DomainException(409, "merchant.phone_exists", "A merchant user with this phone number already exists.");
        }

        // 5. Create MerchantUser with Owner role and Active status so user can access portal immediately to complete onboarding
        var merchantUser = new MerchantUser
        {
            OrganizationId = organization?.Id,
            MerchantId = merchant.Id,
            UserId = identityUser.Id,
            FullName = fullName,
            Email = email ?? string.Empty,
            Phone = phone,
            Role = MerchantUserRole.Owner,
            Status = MerchantUserStatus.Active
        };
        dbContext.MerchantUsers.Add(merchantUser);

        // 6. Create MerchantApplication
        var application = new MerchantApplication
        {
            MerchantId = merchant.Id,
            ApplicationType = MerchantApplicationType.New,
            Status = targetAppStatus,
            SubmittedAtUtc = submittedAt,
            DecidedAtUtc = null,
            DecisionReason = null,
            MetadataJson = JsonSerializer.Serialize(new
            {
                tin = request.Tin?.Trim(),
                legalEntityType = request.LegalEntityType.ToString(),
                registrationNumber
            })
        };
        dbContext.MerchantApplications.Add(application);

        // 7. Record status history
        var statusHistory = new MerchantStatusHistory
        {
            MerchantId = merchant.Id,
            OldStatus = "None",
            NewStatus = targetStatus.ToString(),
            Reason = request.IsDraft ? "Application created in draft state" : "Initial merchant application submitted",
            Notes = $"Initial onboarding for {legalName}"
        };
        dbContext.MerchantStatusHistories.Add(statusHistory);

        await dbContext.SaveChangesAsync(cancellationToken);

        if (targetStatus == MerchantStatus.Submitted)
        {
            registrationEventHub?.Publish(new MerchantRegistrationEvent(
                merchant.Id,
                merchant.Name,
                merchant.LegalName,
                merchant.TradingName,
                merchant.Status.ToString(),
                request.Tin?.Trim(),
                merchant.CreatedAtUtc));
        }

        return new MerchantDto(
            merchant.Id,
            merchant.LegalName ?? merchant.Name,
            merchant.TradingName,
            request.Tin?.Trim(),
            merchant.Status,
            merchant.SupportPhone,
            merchant.SupportEmail,
            organization?.Id,
            organization?.Name,
            joinedExistingOrganization,
            merchant.LegalEntityType,
            merchant.RegistrationNumber,
            merchant.BusinessSector,
            merchant.PhysicalAddress,
            merchant.Website
        );
    }

    public async Task<MerchantDto> UpdateApplicationAsync(
        Guid userId,
        UpdateMerchantApplicationRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.LegalName))
        {
            throw new DomainException(400, "merchant.legal_name_required", "Registered legal entity name is required.");
        }

        var merchantId = await ResolveMerchantIdForUserAsync(userId, cancellationToken);
        if (!merchantId.HasValue)
        {
            throw new DomainException(404, "merchant.not_found", "No merchant profile found for current user.");
        }

        var merchant = await dbContext.Merchants
            .Include(m => m.Applications)
            .FirstOrDefaultAsync(m => m.Id == merchantId.Value, cancellationToken)
            ?? throw new DomainException(404, "merchant.not_found", "Merchant not found.");

        var legalName = request.LegalName.Trim();
        var tradeName = string.IsNullOrWhiteSpace(request.TradeName) ? legalName : request.TradeName.Trim();
        var tin = string.IsNullOrWhiteSpace(request.Tin) ? null : request.Tin.Trim();

        // Validate and enforce unique Tax Identification Number (TIN) if provided
        if (!string.IsNullOrWhiteSpace(tin))
        {
            if (!Regex.IsMatch(tin, @"^\d{10}$"))
            {
                throw new DomainException(400, "merchant.tin_invalid", "Tax Identification Number (TIN) must be exactly 10 digits.");
            }

            if (await IsTinRegisteredAsync(tin, merchant.Id, cancellationToken))
            {
                throw new DomainException(409, "merchant.tin_exists", "A merchant with this Tax Identification Number (TIN) already exists.");
            }
        }
        var registrationNumber = string.IsNullOrWhiteSpace(request.RegistrationNumber) ? null : request.RegistrationNumber.Trim();
        var businessSector = string.IsNullOrWhiteSpace(request.BusinessSector) ? null : request.BusinessSector.Trim();
        var physicalAddress = string.IsNullOrWhiteSpace(request.PhysicalAddress) ? null : request.PhysicalAddress.Trim();
        var supportPhone = string.IsNullOrWhiteSpace(request.SupportPhone) ? merchant.SupportPhone : request.SupportPhone.Trim();
        var supportEmail = string.IsNullOrWhiteSpace(request.SupportEmail) ? merchant.SupportEmail : request.SupportEmail.Trim().ToLowerInvariant();
        var website = string.IsNullOrWhiteSpace(request.Website) ? null : request.Website.Trim();

        var oldLegalName = merchant.LegalName;
        var oldTin = ReadTin(merchant.MetadataJson);

        void AuditBusinessField(string fieldName, string? oldValue, string? newValue, bool maskTin = false, bool maskPhone = false)
        {
            if (string.Equals(oldValue ?? string.Empty, newValue ?? string.Empty, StringComparison.Ordinal))
            {
                return;
            }

            dbContext.MerchantAuditLogs.Add(new MerchantAuditLog
            {
                MerchantId = merchant.Id,
                ActorUserId = userId == Guid.Empty ? null : userId,
                ActorEmail = string.Empty,
                ActionType = "BusinessInformationUpdated",
                FieldName = fieldName,
                OldValue = maskTin ? MaskTin(oldValue) : maskPhone ? MaskPhoneNumber(oldValue) : oldValue,
                NewValue = maskTin ? MaskTin(newValue) : maskPhone ? MaskPhoneNumber(newValue) : newValue,
                Reason = $"Business information field {fieldName} updated."
            });
        }

        AuditBusinessField("LegalName", oldLegalName ?? merchant.Name, legalName);
        AuditBusinessField("TradingName", merchant.TradingName, tradeName);
        AuditBusinessField("LegalEntityType", merchant.LegalEntityType.ToString(), request.LegalEntityType.ToString());
        AuditBusinessField("Tin", oldTin, tin, maskTin: true);
        AuditBusinessField("RegistrationNumber", merchant.RegistrationNumber, registrationNumber);
        AuditBusinessField("BusinessSector", merchant.BusinessSector, businessSector);
        AuditBusinessField("PhysicalAddress", merchant.PhysicalAddress, physicalAddress);
        AuditBusinessField("SupportPhone", merchant.SupportPhone, supportPhone, maskPhone: true);
        AuditBusinessField("SupportEmail", merchant.SupportEmail, supportEmail);
        AuditBusinessField("Website", merchant.Website, website);

        merchant.LegalName = legalName;
        merchant.TradingName = tradeName;
        merchant.Name = tradeName;
        merchant.LegalEntityType = request.LegalEntityType;
        merchant.RegistrationNumber = registrationNumber;
        merchant.BusinessSector = businessSector;
        merchant.PhysicalAddress = physicalAddress;
        merchant.SupportPhone = supportPhone;
        merchant.SupportEmail = supportEmail;
        merchant.Website = website;
        merchant.MetadataJson = JsonSerializer.Serialize(new
        {
            tin,
            registrationNumber,
            businessSector,
            physicalAddress
        });

        // If legal name changed, sync physical document folder and document records
        if (!string.IsNullOrWhiteSpace(oldLegalName) && !string.Equals(oldLegalName, legalName, StringComparison.OrdinalIgnoreCase))
        {
            var docs = await dbContext.MerchantDocuments
                .Where(d => d.MerchantId == merchant.Id)
                .ToListAsync(cancellationToken);

            foreach (var doc in docs)
            {
                if (!string.IsNullOrWhiteSpace(doc.StorageRef))
                {
                    var ext = Path.GetExtension(doc.StorageRef);
                    if (string.IsNullOrWhiteSpace(ext) && !string.IsNullOrWhiteSpace(doc.FileName))
                    {
                        ext = Path.GetExtension(doc.FileName);
                    }
                    if (string.IsNullOrWhiteSpace(ext))
                    {
                        ext = ".pdf";
                    }

                    var cleanDocType = string.Concat(doc.DocumentType.Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries)).Trim();
                    if (string.IsNullOrWhiteSpace(cleanDocType)) cleanDocType = "Document";
                    var expectedFileName = $"{cleanDocType}{ext.ToLowerInvariant()}";
                    var newStorageRef = await fileStorageService.MoveAsync(doc.StorageRef, legalName, expectedFileName, cancellationToken);
                    if (!string.IsNullOrWhiteSpace(newStorageRef))
                    {
                        doc.StorageRef = newStorageRef;
                        doc.FileName = expectedFileName;
                        doc.UpdatedAtUtc = DateTime.UtcNow;
                    }
                }
            }
        }

        var application = merchant.Applications
            .OrderByDescending(a => a.CreatedAtUtc)
            .FirstOrDefault();

        if (application == null)
        {
            application = new MerchantApplication
            {
                MerchantId = merchant.Id,
                ApplicationType = MerchantApplicationType.New,
                Status = request.SubmitForReview ? MerchantApplicationStatus.Submitted : MerchantApplicationStatus.Draft,
                SubmittedAtUtc = request.SubmitForReview ? DateTime.UtcNow : null,
                MetadataJson = JsonSerializer.Serialize(new
                {
                    tin,
                    legalEntityType = request.LegalEntityType.ToString(),
                    registrationNumber
                })
            };
            dbContext.MerchantApplications.Add(application);
        }
        else
        {
            application.MetadataJson = JsonSerializer.Serialize(new
            {
                tin,
                legalEntityType = request.LegalEntityType.ToString(),
                registrationNumber
            });
        }

        var submittedForReview = request.SubmitForReview &&
            (merchant.Status == MerchantStatus.Draft ||
             merchant.Status == MerchantStatus.Remediation ||
             merchant.Status == MerchantStatus.Rejected);
        if (submittedForReview)
        {
            var oldStatus = merchant.Status.ToString();
            merchant.Status = MerchantStatus.Submitted;
            application.Status = MerchantApplicationStatus.Submitted;
            application.SubmittedAtUtc = DateTime.UtcNow;

            dbContext.MerchantStatusHistories.Add(new MerchantStatusHistory
            {
                MerchantId = merchant.Id,
                OldStatus = oldStatus,
                NewStatus = MerchantStatus.Submitted.ToString(),
                Reason = oldStatus == MerchantStatus.Rejected.ToString()
                    ? "Merchant re-submitted application for approval after previous rejection"
                    : "Merchant submitted completed application for verification",
                Notes = $"Submitted for legal entity {legalName} ({request.LegalEntityType})"
            });

            dbContext.MerchantAuditLogs.Add(new MerchantAuditLog
            {
                MerchantId = merchant.Id,
                ActorUserId = userId == Guid.Empty ? null : userId,
                ActorEmail = string.Empty,
                ActionType = "MerchantStatusTransition",
                FieldName = "Status",
                OldValue = oldStatus,
                NewValue = merchant.Status.ToString(),
                Reason = "Merchant submitted the Account application for verification."
            });
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        if (submittedForReview)
        {
            registrationEventHub?.Publish(new MerchantRegistrationEvent(
                merchant.Id,
                merchant.Name,
                merchant.LegalName,
                merchant.TradingName,
                merchant.Status.ToString(),
                tin,
                merchant.CreatedAtUtc));
        }

        return await MapToDtoAsync(merchant, false, cancellationToken);
    }

    private static string? ReadTin(string? metadataJson)
    {
        if (string.IsNullOrWhiteSpace(metadataJson)) return null;
        try
        {
            using var document = JsonDocument.Parse(metadataJson);
            return document.RootElement.TryGetProperty("tin", out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? MaskTin(string? value) =>
        string.IsNullOrWhiteSpace(value) ? value : $"******{value[^Math.Min(4, value.Length)..]}";

    private static string? MaskPhoneNumber(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value;
        var digits = Regex.Replace(value, @"\D", string.Empty);
        if (digits.Length <= 6) return new string('*', digits.Length);
        return $"{digits[..4]}{new string('*', digits.Length - 6)}{digits[^2..]}";
    }

    private async Task<Guid?> ResolveMerchantIdForUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (userId != Guid.Empty)
        {
            var merchantId = await dbContext.MerchantUsers
                .AsNoTracking()
                .Where(mu => mu.UserId == userId && mu.MerchantId.HasValue && mu.Status == MerchantUserStatus.Active)
                .OrderByDescending(mu => mu.CreatedAtUtc)
                .Select(mu => mu.MerchantId)
                .FirstOrDefaultAsync(cancellationToken);

            if (merchantId.HasValue)
            {
                return merchantId;
            }
        }

        return null;
    }

    private async Task<MerchantDto> MapToDtoAsync(
        Merchant merchant,
        bool joinedExistingOrganization,
        CancellationToken cancellationToken)
    {
        string? orgName = null;
        if (merchant.OrganizationId.HasValue)
        {
            orgName = await dbContext.Organizations
                .AsNoTracking()
                .Where(o => o.Id == merchant.OrganizationId.Value)
                .Select(o => o.Name)
                .FirstOrDefaultAsync(cancellationToken);
        }

        string? tin = null;
        try
        {
            using var doc = JsonDocument.Parse(merchant.MetadataJson);
            if (doc.RootElement.TryGetProperty("tin", out var tinProp))
            {
                tin = tinProp.GetString();
            }
        }
        catch { }

        return new MerchantDto(
            merchant.Id,
            merchant.LegalName ?? merchant.Name,
            merchant.TradingName,
            tin,
            merchant.Status,
            merchant.SupportPhone,
            merchant.SupportEmail,
            merchant.OrganizationId,
            orgName,
            joinedExistingOrganization,
            merchant.LegalEntityType,
            merchant.RegistrationNumber,
            merchant.BusinessSector,
            merchant.PhysicalAddress,
            merchant.Website
        );
    }

    private async Task<bool> IsTinRegisteredAsync(string rawTin, Guid? excludeMerchantId, CancellationToken cancellationToken)
    {
        var query = dbContext.Merchants.AsNoTracking();

        if (excludeMerchantId.HasValue)
        {
            query = query.Where(m => m.Id != excludeMerchantId.Value);
        }

        if (dbContext.Database.IsRelational())
        {
            var targetJson = $"{{\"tin\":\"{rawTin}\"}}";
            return await query.AnyAsync(m => EF.Functions.JsonContains(m.MetadataJson, targetJson), cancellationToken);
        }

        return await query.AnyAsync(m =>
            m.MetadataJson.Contains($"\"tin\":\"{rawTin}\"") ||
            m.MetadataJson.Contains($"\"tin\": \"{rawTin}\""),
            cancellationToken);
    }

    public async Task<MerchantDto> UpdateContactInfoAsync(
        Guid userId,
        string? actorEmail,
        string? ipAddress,
        UpdateMerchantContactRequest request,
        CancellationToken cancellationToken = default)
    {
        var merchantId = await ResolveMerchantIdForUserAsync(userId, cancellationToken)
            ?? throw new DomainException(404, "merchant.not_found", "No merchant profile found for current user.");

        var merchant = await dbContext.Merchants
            .FirstOrDefaultAsync(m => m.Id == merchantId, cancellationToken)
            ?? throw new DomainException(404, "merchant.not_found", "Merchant not found.");

        var newTradeName = string.IsNullOrWhiteSpace(request.TradeName) ? merchant.TradingName : request.TradeName.Trim();
        var newSupportPhone = string.IsNullOrWhiteSpace(request.SupportPhone) ? merchant.SupportPhone : request.SupportPhone.Trim();
        var newSupportEmail = string.IsNullOrWhiteSpace(request.SupportEmail) ? merchant.SupportEmail : request.SupportEmail.Trim().ToLowerInvariant();
        var newAddress = string.IsNullOrWhiteSpace(request.PhysicalAddress) ? merchant.PhysicalAddress : request.PhysicalAddress.Trim();
        var newWebsite = string.IsNullOrWhiteSpace(request.Website) ? merchant.Website : request.Website.Trim();

        void AuditIfChanged(string field, string? oldVal, string? newVal)
        {
            if (!string.Equals(oldVal ?? string.Empty, newVal ?? string.Empty, StringComparison.Ordinal))
            {
                dbContext.MerchantAuditLogs.Add(new MerchantAuditLog
                {
                    MerchantId = merchant.Id,
                    ActorUserId = userId == Guid.Empty ? null : userId,
                    ActorEmail = actorEmail ?? string.Empty,
                    ActionType = "ContactUpdated",
                    FieldName = field,
                    OldValue = field == "SupportPhone" ? MaskPhoneNumber(oldVal) : oldVal,
                    NewValue = field == "SupportPhone" ? MaskPhoneNumber(newVal) : newVal,
                    IpAddress = ipAddress,
                    Reason = $"Operational {field} updated by merchant."
                });
            }
        }

        AuditIfChanged("TradingName", merchant.TradingName, newTradeName);
        AuditIfChanged("SupportPhone", merchant.SupportPhone, newSupportPhone);
        AuditIfChanged("SupportEmail", merchant.SupportEmail, newSupportEmail);
        AuditIfChanged("PhysicalAddress", merchant.PhysicalAddress, newAddress);
        AuditIfChanged("Website", merchant.Website, newWebsite);

        // Apply changes WITHOUT touching regulatory merchant.Status!
        merchant.TradingName = newTradeName;
        merchant.Name = newTradeName ?? merchant.Name;
        merchant.SupportPhone = newSupportPhone;
        merchant.SupportEmail = newSupportEmail;
        merchant.PhysicalAddress = newAddress;
        merchant.Website = newWebsite;
        merchant.UpdatedAtUtc = DateTime.UtcNow;

        await dbContext.SaveChangesAsync(cancellationToken);
        return await MapToDtoAsync(merchant, false, cancellationToken);
    }

    public async Task<PagedResult<MerchantAuditLogDto>> GetAuditLogsAsync(
        Guid userId,
        int page = 1,
        CancellationToken cancellationToken = default)
    {
        var merchantId = await ResolveMerchantIdForUserAsync(userId, cancellationToken)
            ?? throw new DomainException(404, "merchant.not_found", "No merchant profile found for current user.");

        const int pageSize = 10;
        page = Math.Max(1, page);

        var query = dbContext.MerchantAuditLogs
            .AsNoTracking()
            .Where(a => a.MerchantId == merchantId && (
                // Keep the Account page history focused on profile, KYC,
                // verification, and settlement-account changes. Broader
                // merchant audit events belong in the separate audit view.
                (a.ActionType == "ContactUpdated" &&
                    (a.FieldName == "TradingName" || a.FieldName == "SupportPhone" ||
                     a.FieldName == "SupportEmail" || a.FieldName == "PhysicalAddress" ||
                     a.FieldName == "Website")) ||
                a.ActionType == "BusinessInformationUpdated" ||
                a.ActionType == "DocumentUploaded" ||
                a.ActionType == "DocumentReplaced" ||
                a.ActionType == "DocumentDeleted" ||
                a.ActionType == "DocumentVerificationVerdict" ||
                (a.ActionType == "MerchantStatusTransition" && a.FieldName == "Status" &&
                    (a.OldValue == "Draft" || a.OldValue == "Submitted" || a.OldValue == "UnderReview" || a.OldValue == "Rejected" || a.OldValue == "Remediation") &&
                    (a.NewValue == "Draft" || a.NewValue == "Submitted" || a.NewValue == "UnderReview" || a.NewValue == "Rejected" || a.NewValue == "Remediation")) ||
                a.ActionType == "MerchantApplicationApproved" ||
                a.ActionType == "MerchantApplicationRejected" ||
                a.ActionType == "SettlementAccountCreated" ||
                a.ActionType == "SettlementAccountUpdated"));

        var totalCount = await query.CountAsync(cancellationToken);
        var totalPages = (int)Math.Ceiling(totalCount / (double)pageSize);
        page = Math.Clamp(page, 1, Math.Max(1, totalPages));

        var logs = await query
            .OrderByDescending(a => a.CreatedAtUtc)
            .ThenByDescending(a => a.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(a => new MerchantAuditLogDto(
                a.Id,
                a.MerchantId,
                a.ActorUserId,
                a.ActorEmail,
                a.ActionType,
                a.FieldName,
                a.OldValue,
                a.NewValue,
                a.IpAddress,
                a.Reason,
                a.CreatedAtUtc))
            .ToListAsync(cancellationToken);

        return new PagedResult<MerchantAuditLogDto>(page, pageSize, totalCount, totalPages, logs);
    }

    private static readonly List<EventNotificationPreferenceDto> DefaultEventChannels =
    [
        new("payment_succeeded", "Payment Succeeded", "Sent immediately when a customer checkout is successfully completed.", true, true),
        new("payment_failed", "Payment Failed", "Alert when a transaction fails, times out, or is declined by payment network.", true, false),
        new("refund_processed", "Refund Processed", "Notice when a customer refund is approved and issued.", true, false),
        new("payout_processed", "Payout Disbursed", "Notification when settlement funds are transferred to your bank account.", true, true),
        new("dispute_created", "Dispute / Chargeback", "Urgent alert when a customer challenges a transaction or files a dispute.", true, true),
        new("settlement_digest", "Daily Settlement Digest", "Midnight summary report of net sales volume, settled funds, and fees.", true, false),
        new("security_alert", "Security & System Alerts", "Security notice on new device logins, password resets, or API key changes.", true, true)
    ];

    public async Task<MerchantPreferencesDto> GetPreferencesAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var merchantId = await ResolveMerchantIdForUserAsync(userId, cancellationToken)
            ?? throw new DomainException(404, "merchant.not_found", "No merchant profile found for current user.");

        var merchant = await dbContext.Merchants
            .AsNoTracking()
            .FirstOrDefaultAsync(m => m.Id == merchantId, cancellationToken)
            ?? throw new DomainException(404, "merchant.not_found", "Merchant not found.");

        MerchantPreferencesDto? prefs = null;
        if (!string.IsNullOrWhiteSpace(merchant.MetadataJson))
        {
            try
            {
                using var doc = JsonDocument.Parse(merchant.MetadataJson);
                if (doc.RootElement.TryGetProperty("preferences", out var prefElement))
                {
                    prefs = JsonSerializer.Deserialize<MerchantPreferencesDto>(prefElement.GetRawText(), new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    });
                }
            }
            catch
            {
                // Fallback to default preferences
            }
        }

        var language = string.IsNullOrWhiteSpace(prefs?.Language) ? "en" : prefs.Language;
        var timezone = string.IsNullOrWhiteSpace(prefs?.Timezone) ? "Africa/Addis_Ababa" : prefs.Timezone;
        var dateFormat = string.IsNullOrWhiteSpace(prefs?.DateFormat) ? "DD/MM/YYYY" : prefs.DateFormat;
        var preferredCurrency = string.IsNullOrWhiteSpace(prefs?.PreferredCurrency) ? "ETB" : prefs.PreferredCurrency;
        var checkoutTimeout = string.IsNullOrWhiteSpace(prefs?.CheckoutTimeout) ? "30" : prefs.CheckoutTimeout;
        var autoRetryFailed = prefs?.AutoRetryFailed ?? true;
        var allowPartialRefunds = prefs?.AllowPartialRefunds ?? false;
        var notificationEmail = string.IsNullOrWhiteSpace(prefs?.NotificationEmail) ? (merchant.SupportEmail ?? string.Empty) : prefs.NotificationEmail;
        var notificationPhone = string.IsNullOrWhiteSpace(prefs?.NotificationPhone) ? (merchant.SupportPhone ?? string.Empty) : prefs.NotificationPhone;
        var customerReceiptEmail = prefs?.CustomerReceiptEmail ?? true;
        var customerReceiptSms = prefs?.CustomerReceiptSms ?? false;

        var eventChannels = new List<EventNotificationPreferenceDto>();
        var existingDict = prefs?.EventChannels?.ToDictionary(e => e.EventKey, StringComparer.OrdinalIgnoreCase)
            ?? new Dictionary<string, EventNotificationPreferenceDto>(StringComparer.OrdinalIgnoreCase);

        foreach (var def in DefaultEventChannels)
        {
            if (existingDict.TryGetValue(def.EventKey, out var existing))
            {
                eventChannels.Add(new EventNotificationPreferenceDto(
                    def.EventKey,
                    def.EventName,
                    def.Description,
                    existing.EmailEnabled,
                    existing.SmsEnabled));
            }
            else
            {
                eventChannels.Add(def);
            }
        }

        var callbackUrl = prefs?.CallbackUrl;
        var returnUrl = prefs?.ReturnUrl;

        return new MerchantPreferencesDto(
            language,
            timezone,
            dateFormat,
            preferredCurrency,
            checkoutTimeout,
            autoRetryFailed,
            allowPartialRefunds,
            notificationEmail,
            notificationPhone,
            customerReceiptEmail,
            customerReceiptSms,
            eventChannels,
            callbackUrl,
            returnUrl);
    }

    public async Task<MerchantPreferencesDto> UpdatePreferencesAsync(
        Guid userId,
        MerchantPreferencesDto preferences,
        CancellationToken cancellationToken = default)
    {
        var merchantId = await ResolveMerchantIdForUserAsync(userId, cancellationToken)
            ?? throw new DomainException(404, "merchant.not_found", "No merchant profile found for current user.");

        var merchant = await dbContext.Merchants
            .FirstOrDefaultAsync(m => m.Id == merchantId, cancellationToken)
            ?? throw new DomainException(404, "merchant.not_found", "Merchant not found.");

        JsonObject rootNode;
        if (!string.IsNullOrWhiteSpace(merchant.MetadataJson))
        {
            try
            {
                rootNode = JsonNode.Parse(merchant.MetadataJson)?.AsObject() ?? new JsonObject();
            }
            catch
            {
                rootNode = new JsonObject();
            }
        }
        else
        {
            rootNode = new JsonObject();
        }

        MerchantPreferencesDto current = await GetPreferencesAsync(userId, cancellationToken);

        var mergedLanguage = string.IsNullOrWhiteSpace(preferences.Language) ? current.Language : preferences.Language.Trim();
        var mergedTimezone = string.IsNullOrWhiteSpace(preferences.Timezone) ? current.Timezone : preferences.Timezone.Trim();
        var mergedDateFormat = string.IsNullOrWhiteSpace(preferences.DateFormat) ? current.DateFormat : preferences.DateFormat.Trim();
        var mergedCurrency = string.IsNullOrWhiteSpace(preferences.PreferredCurrency) ? current.PreferredCurrency : preferences.PreferredCurrency.Trim();
        var mergedTimeout = string.IsNullOrWhiteSpace(preferences.CheckoutTimeout) ? current.CheckoutTimeout : preferences.CheckoutTimeout.Trim();
        var autoRetry = preferences.AutoRetryFailed;
        var allowRefunds = preferences.AllowPartialRefunds;
        var notifEmail = preferences.NotificationEmail ?? current.NotificationEmail;
        var notifPhone = preferences.NotificationPhone ?? current.NotificationPhone;
        var custReceiptEmail = preferences.CustomerReceiptEmail;
        var custReceiptSms = preferences.CustomerReceiptSms;

        var mergedChannels = new List<EventNotificationPreferenceDto>();
        var incomingDict = preferences.EventChannels?.ToDictionary(e => e.EventKey, StringComparer.OrdinalIgnoreCase)
            ?? current.EventChannels?.ToDictionary(e => e.EventKey, StringComparer.OrdinalIgnoreCase)
            ?? new Dictionary<string, EventNotificationPreferenceDto>(StringComparer.OrdinalIgnoreCase);

        foreach (var def in DefaultEventChannels)
        {
            if (incomingDict.TryGetValue(def.EventKey, out var item))
            {
                mergedChannels.Add(new EventNotificationPreferenceDto(
                    def.EventKey,
                    def.EventName,
                    def.Description,
                    item.EmailEnabled,
                    item.SmsEnabled));
            }
            else
            {
                mergedChannels.Add(def);
            }
        }

        var callbackUrl = preferences.CallbackUrl != null ? (string.IsNullOrWhiteSpace(preferences.CallbackUrl) ? null : preferences.CallbackUrl.Trim()) : current.CallbackUrl;
        var returnUrl = preferences.ReturnUrl != null ? (string.IsNullOrWhiteSpace(preferences.ReturnUrl) ? null : preferences.ReturnUrl.Trim()) : current.ReturnUrl;

        var toSave = new MerchantPreferencesDto(
            mergedLanguage,
            mergedTimezone,
            mergedDateFormat,
            mergedCurrency,
            mergedTimeout,
            autoRetry,
            allowRefunds,
            notifEmail,
            notifPhone,
            custReceiptEmail,
            custReceiptSms,
            mergedChannels,
            callbackUrl,
            returnUrl);

        rootNode["preferences"] = JsonSerializer.SerializeToNode(toSave);
        merchant.MetadataJson = rootNode.ToJsonString();
        merchant.UpdatedAtUtc = DateTime.UtcNow;

        await dbContext.SaveChangesAsync(cancellationToken);
        return toSave;
    }

    public async Task<PingTestResultDto> TestPingUrlAsync(string url, string httpMethod = "POST", CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return new PingTestResultDto(false, null, "Invalid URL. Please enter a valid HTTP or HTTPS destination.", 0);
        }

        var sw = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            // SSRF-guarded: a merchant must not be able to probe AllTech's internal network with this ping.
            using var client = httpClientFactory?.CreateClient(OutboundUrlGuard.ClientName)
                               ?? new HttpClient(OutboundUrlGuard.CreateHandler(allowPrivateTargets: false));
            client.Timeout = TimeSpan.FromSeconds(6);

            var method = string.Equals(httpMethod, "GET", StringComparison.OrdinalIgnoreCase)
                ? HttpMethod.Get
                : HttpMethod.Post;

            using var req = new HttpRequestMessage(method, uri);
            req.Headers.Add("User-Agent", "AllTech-Ping-Verifier/1.0");

            if (method == HttpMethod.Post)
            {
                var sampleBody = new
                {
                    @event = "ping.test",
                    timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                    message = "AllTech Callback Verification Ping"
                };
                req.Content = new StringContent(
                    JsonSerializer.Serialize(sampleBody),
                    System.Text.Encoding.UTF8,
                    "application/json");
            }

            using var resp = await client.SendAsync(req, cancellationToken);
            sw.Stop();

            var statusCode = (int)resp.StatusCode;
            var isSuccess = resp.IsSuccessStatusCode;

            return new PingTestResultDto(
                isSuccess,
                statusCode,
                isSuccess
                    ? $"Ping succeeded with status {(int)resp.StatusCode} ({resp.ReasonPhrase}). Destination server is active and reachable."
                    : $"Destination server responded with error status {(int)resp.StatusCode} ({resp.ReasonPhrase}).",
                sw.ElapsedMilliseconds);
        }
        catch (TaskCanceledException)
        {
            sw.Stop();
            return new PingTestResultDto(false, 408, "Request timed out after 6 seconds. Destination server took too long to respond.", sw.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            sw.Stop();
            return new PingTestResultDto(false, null, $"Connection failed: {ex.Message}", sw.ElapsedMilliseconds);
        }
    }

    public async Task<TransactionInquiryResponseDto> InquireTransactionAsync(
        Guid userId,
        string transactionId,
        CancellationToken cancellationToken = default)
    {
        var merchantId = await ResolveMerchantIdForUserAsync(userId, cancellationToken)
            ?? throw new DomainException(404, "merchant.not_found", "No merchant profile found for current user.");

        if (string.IsNullOrWhiteSpace(transactionId))
        {
            throw new DomainException(400, "transaction.id_required", "Transaction ID or reference is required.");
        }

        var cleanId = transactionId.Trim();

        // MER-02-T04: Polling rate-limit & cooldown protection
        var cooldownKey = $"cooldown:inquiry:{merchantId}:{cleanId}";
        if (memoryCache != null && memoryCache.TryGetValue<TransactionInquiryResponseDto>(cooldownKey, out var cachedInquiry) && cachedInquiry != null)
        {
            return cachedInquiry with
            {
                Message = "Recent status check returned (cooldown active to prevent provider throttling).",
                RateLimited = true,
                RetryAfterSeconds = 15
            };
        }

        // The status comes from the Payment module's real provider inquiry; nothing is synthesised here.
        if (paymentApiClient is null)
        {
            throw new DomainException(503, "payment.unavailable", "Payment service integration is not configured, so the provider cannot be queried.");
        }

        var inquiry = await paymentApiClient.InquirePaymentStatusAsync(merchantId, cleanId, cancellationToken)
            ?? throw new DomainException(404, "transaction.not_found", $"Transaction '{cleanId}' was not found in the payment records.");

        try
        {
            var audit = new MerchantAuditLog
            {
                MerchantId = merchantId,
                ActorUserId = userId,
                ActionType = "ProviderInquiry",
                FieldName = "TransactionStatus",
                OldValue = "PENDING",
                NewValue = inquiry.Status,
                Reason = $"On-demand provider inquiry performed for transaction '{cleanId}' (Provider ref: {inquiry.ProviderReference ?? "n/a"}).",
                CreatedAtUtc = inquiry.CheckedAtUtc
            };
            dbContext.MerchantAuditLogs.Add(audit);
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (Exception)
        {
            // Non-critical audit trail logging
        }

        return new TransactionInquiryResponseDto(
            cleanId,
            inquiry.Status,
            inquiry.IsPaid,
            inquiry.ProviderReference,
            inquiry.Message,
            inquiry.CheckedAtUtc);
    }

    public async Task<IReadOnlyList<MerchantHistoryItemDto>> GetMerchantHistoryAsync(Guid merchantId, CancellationToken cancellationToken = default)
    {
        var merchantExists = await dbContext.Merchants.AnyAsync(m => m.Id == merchantId, cancellationToken);
        if (!merchantExists)
        {
            throw new DomainException(404, "merchant.not_found", $"Merchant with ID '{merchantId}' was not found.");
        }

        var auditLogs = await dbContext.MerchantAuditLogs
            .AsNoTracking()
            .Where(a => a.MerchantId == merchantId)
            .OrderByDescending(a => a.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        var statusHistories = await dbContext.MerchantStatusHistories
            .AsNoTracking()
            .Where(s => s.MerchantId == merchantId)
            .OrderByDescending(s => s.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        var list = new List<MerchantHistoryItemDto>();

        foreach (var al in auditLogs)
        {
            var actor = !string.IsNullOrWhiteSpace(al.ActorEmail)
                ? al.ActorEmail
                : (al.ActorUserId.HasValue ? al.ActorUserId.Value.ToString() : "system");

            var detail = al.Reason ?? (!string.IsNullOrWhiteSpace(al.FieldName) ? $"{al.FieldName}: {al.OldValue} -> {al.NewValue}" : string.Empty);

            list.Add(new MerchantHistoryItemDto(
                al.Id,
                al.MerchantId,
                al.ActionType,
                actor,
                detail,
                al.CreatedAtUtc));
        }

        foreach (var sh in statusHistories)
        {
            var alreadyInAudit = list.Any(h => Math.Abs((h.AtUtc - sh.CreatedAtUtc).TotalSeconds) < 2);
            if (!alreadyInAudit)
            {
                list.Add(new MerchantHistoryItemDto(
                    sh.Id,
                    sh.MerchantId,
                    $"StatusChange:{sh.NewStatus}",
                    sh.ChangedBy != Guid.Empty ? sh.ChangedBy.ToString() : "system",
                    sh.Reason ?? sh.Notes,
                    sh.CreatedAtUtc));
            }
        }

        return list.OrderByDescending(h => h.AtUtc).ToList();
    }

    public async Task<MerchantIntegrationInfoDto> GetMerchantIntegrationAsync(Guid merchantId, CancellationToken cancellationToken = default)
    {
        var merchant = await dbContext.Merchants
            .AsNoTracking()
            .FirstOrDefaultAsync(m => m.Id == merchantId, cancellationToken);

        if (merchant == null)
        {
            throw new DomainException(404, "merchant.not_found", $"Merchant with ID '{merchantId}' was not found.");
        }

        var integration = await dbContext.MerchantIntegrations
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.MerchantId == merchantId, cancellationToken);

        var developer = await dbContext.Developers
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.Email == merchant.SupportEmail || d.CompanyName == merchant.LegalName || d.CompanyName == merchant.Name, cancellationToken);

        var devApp = developer != null
            ? await dbContext.Applications.AsNoTracking().FirstOrDefaultAsync(a => a.DeveloperId == developer.Id, cancellationToken)
            : null;

        var apiKey = devApp != null
            ? await dbContext.ApiKeys.AsNoTracking().Where(k => k.ApplicationId == devApp.Id && k.Status == AllTech.Merchants.Infrastructure.Enums.Developers.ApiKeyStatus.Active).OrderByDescending(k => k.CreatedAtUtc).FirstOrDefaultAsync(cancellationToken)
            : null;

        var webhookEndpoint = devApp != null
            ? await dbContext.WebhookEndpoints.AsNoTracking().Where(w => w.ApplicationId == devApp.Id).OrderByDescending(w => w.CreatedAtUtc).FirstOrDefaultAsync(cancellationToken)
            : null;

        var lastDelivery = webhookEndpoint != null
            ? await dbContext.WebhookDeliveries.AsNoTracking().Where(d => d.WebhookEndpointId == webhookEndpoint.Id).OrderByDescending(d => d.CreatedAtUtc).FirstOrDefaultAsync(cancellationToken)
            : null;

        var keys = new List<MerchantIntegrationKeyDto>();

        if (apiKey != null)
        {
            var pubPrefix = apiKey.Environment == AllTech.Shared.Enums.AppEnvironment.Production ? "pk_live_" : "pk_test_";
            keys.Add(new MerchantIntegrationKeyDto("Publishable", $"{pubPrefix}{apiKey.ApplicationId:N}", "public"));
            keys.Add(new MerchantIntegrationKeyDto("Secret", $"{apiKey.KeyPrefix}************************", "secret"));
        }
        else if (integration != null)
        {
            var pubPrefix = integration.IsLive ? "pk_live_" : "pk_test_";
            keys.Add(new MerchantIntegrationKeyDto("Publishable", $"{pubPrefix}{merchant.Id:N}", "public"));
            var secPrefix = integration.IsLive ? "sk_live_" : "sk_test_";
            keys.Add(new MerchantIntegrationKeyDto("Secret", $"{secPrefix}************************", "secret"));
        }

        MerchantIntegrationWebhookDto? webhookDto = null;
        if (webhookEndpoint != null)
        {
            webhookDto = new MerchantIntegrationWebhookDto(
                webhookEndpoint.Url,
                webhookEndpoint.IsActive ? "active" : "inactive",
                lastDelivery?.CreatedAtUtc,
                lastDelivery?.Status.ToString().ToLowerInvariant());
        }
        else if (integration != null && !string.IsNullOrWhiteSpace(integration.WebhookUrl))
        {
            webhookDto = new MerchantIntegrationWebhookDto(
                integration.WebhookUrl,
                integration.Status.ToString().ToLowerInvariant(),
                null,
                null);
        }

        if (keys.Count == 0 && webhookDto == null)
        {
            return new MerchantIntegrationInfoDto(Array.Empty<MerchantIntegrationKeyDto>(), null);
        }

        return new MerchantIntegrationInfoDto(keys, webhookDto);
    }

    public async Task<IReadOnlyList<MerchantRiskFlagDto>> GetMerchantRiskFlagsAsync(Guid merchantId, CancellationToken cancellationToken = default)
    {
        var merchant = await dbContext.Merchants
            .AsNoTracking()
            .Include(m => m.BeneficialOwners)
            .Include(m => m.ComplianceReviews)
            .Include(m => m.Documents)
            .FirstOrDefaultAsync(m => m.Id == merchantId, cancellationToken);

        if (merchant == null)
        {
            throw new DomainException(404, "merchant.not_found", $"Merchant with ID '{merchantId}' was not found.");
        }

        var settlementAccount = await dbContext.SettlementAccounts
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.MerchantId == merchantId, cancellationToken);

        var flags = new List<MerchantRiskFlagDto>();

        // 1. Beneficial Owners PEP check
        foreach (var bo in merchant.BeneficialOwners)
        {
            if (bo.IsPep)
            {
                flags.Add(new MerchantRiskFlagDto("pep", $"Owner PEP: {bo.FullName}", "warning"));
            }
            else if (bo.PepCheckedAtUtc.HasValue)
            {
                flags.Add(new MerchantRiskFlagDto("pep", $"Owner PEP cleared ({bo.FullName})", "info"));
            }
        }

        // 2. Compliance Reviews (Sanctions, AML, KYB)
        foreach (var cr in merchant.ComplianceReviews)
        {
            var typeStr = cr.ReviewType.ToString().ToLowerInvariant();
            switch (cr.ReviewType)
            {
                case ComplianceReviewType.Sanctions:
                    flags.Add(cr.Outcome == ComplianceReviewOutcome.Approve
                        ? new MerchantRiskFlagDto("sanctions", "Sanctions screen clear", "info")
                        : new MerchantRiskFlagDto("sanctions", "Sanctions review flagged", cr.Outcome == ComplianceReviewOutcome.Reject ? "critical" : "warning"));
                    break;
                case ComplianceReviewType.Aml:
                    flags.Add(cr.Outcome == ComplianceReviewOutcome.Approve
                        ? new MerchantRiskFlagDto("aml", "AML screening clear", "info")
                        : new MerchantRiskFlagDto("aml", "AML screening alert", cr.Outcome == ComplianceReviewOutcome.Reject ? "critical" : "warning"));
                    break;
                case ComplianceReviewType.Kyb:
                    flags.Add(cr.Outcome == ComplianceReviewOutcome.Approve
                        ? new MerchantRiskFlagDto("kyb", "KYB verification completed", "info")
                        : new MerchantRiskFlagDto("kyb", "KYB review required", "warning"));
                    break;
                default:
                    if (cr.Outcome == ComplianceReviewOutcome.Reject || cr.Outcome == ComplianceReviewOutcome.Escalate)
                    {
                        flags.Add(new MerchantRiskFlagDto(typeStr, $"{cr.ReviewType} review escalated/rejected", "critical"));
                    }
                    break;
            }
        }

        // 3. Document scanning & verification status
        foreach (var doc in merchant.Documents)
        {
            var title = doc.FileName ?? doc.DocumentType;
            var scanStatus = "Clean";
            if (!string.IsNullOrWhiteSpace(doc.MetadataJson))
            {
                try
                {
                    using var parsed = System.Text.Json.JsonDocument.Parse(doc.MetadataJson);
                    if (parsed.RootElement.TryGetProperty("scanStatus", out var scanProp))
                    {
                        scanStatus = scanProp.GetString() ?? "Clean";
                    }
                }
                catch { }
            }

            if (!string.Equals(scanStatus, "clean", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(scanStatus, "passed", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(scanStatus))
            {
                flags.Add(new MerchantRiskFlagDto("document_scan", $"Document scan {scanStatus}: {title}", "critical"));
            }
            if (doc.Status == MerchantDocumentStatus.Rejected)
            {
                flags.Add(new MerchantRiskFlagDto("document_rejected", $"Document rejected: {title}", "warning"));
            }
            else if (doc.Status == MerchantDocumentStatus.Expired)
            {
                flags.Add(new MerchantRiskFlagDto("document_expired", $"Document expired: {title}", "warning"));
            }
        }

        // 4. Merchant Risk Tier
        if (merchant.RiskTier == MerchantRiskTier.High)
        {
            flags.Add(new MerchantRiskFlagDto("high_risk_tier", "High risk tier assigned", "warning"));
        }
        else if (merchant.RiskTier == MerchantRiskTier.Elevated)
        {
            flags.Add(new MerchantRiskFlagDto("elevated_risk_tier", "Elevated risk tier assigned", "info"));
        }

        // 5. Merchant Status
        if (merchant.Status == MerchantStatus.Restricted)
        {
            flags.Add(new MerchantRiskFlagDto("account_restricted", "Merchant account is restricted", "warning"));
        }
        else if (merchant.Status == MerchantStatus.Suspended)
        {
            flags.Add(new MerchantRiskFlagDto("account_suspended", "Merchant account is suspended", "critical"));
        }

        // 6. Settlement Account holds / suspensions
        if (settlementAccount != null)
        {
            if (settlementAccount.Status == SettlementAccountStatus.Suspended)
            {
                flags.Add(new MerchantRiskFlagDto("settlement_suspended", "Settlement payouts suspended", "critical"));
            }
            else if (settlementAccount.VerificationHoldExpiresAtUtc > DateTime.UtcNow)
            {
                flags.Add(new MerchantRiskFlagDto("settlement_hold", "Settlement verification hold active", "warning"));
            }
        }

        return flags;
    }

    public async Task<PagedResult<MerchantIntegrationListItemDto>> ListMerchantIntegrationsAsync(
        MerchantIntegrationListQuery query,
        CancellationToken cancellationToken = default)
    {
        var page = query.Page < 1 ? 1 : query.Page;
        var pageSize = query.PageSize is < 1 or > 100 ? 20 : query.PageSize;

        var baseQuery = from integration in dbContext.MerchantIntegrations.AsNoTracking()
                        join merchant in dbContext.Merchants.AsNoTracking() on integration.MerchantId equals merchant.Id
                        select new { Integration = integration, Merchant = merchant };

        if (query.MerchantId.HasValue && query.MerchantId.Value != Guid.Empty)
        {
            baseQuery = baseQuery.Where(x => x.Integration.MerchantId == query.MerchantId.Value);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            var searchLower = search.ToLower();

            baseQuery = baseQuery.Where(x =>
                x.Merchant.Name.ToLower().Contains(searchLower) ||
                (x.Merchant.LegalName != null && x.Merchant.LegalName.ToLower().Contains(searchLower)) ||
                (x.Merchant.TradingName != null && x.Merchant.TradingName.ToLower().Contains(searchLower)) ||
                x.Integration.DisplayName.ToLower().Contains(searchLower) ||
                x.Integration.IntegrationType.ToLower().Contains(searchLower) ||
                (x.Integration.WebhookUrl != null && x.Integration.WebhookUrl.ToLower().Contains(searchLower)) ||
                (x.Merchant.SupportEmail != null && x.Merchant.SupportEmail.ToLower().Contains(searchLower)) ||
                (x.Merchant.SupportPhone != null && x.Merchant.SupportPhone.ToLower().Contains(searchLower)));
        }

        if (!string.IsNullOrWhiteSpace(query.IntegrationType))
        {
            var type = query.IntegrationType.Trim();
            baseQuery = baseQuery.Where(x => x.Integration.IntegrationType == type);
        }

        if (query.Status.HasValue)
        {
            baseQuery = baseQuery.Where(x => x.Merchant.Status == query.Status.Value);
        }

        if (query.IntegrationStatus.HasValue)
        {
            baseQuery = baseQuery.Where(x => x.Integration.Status == query.IntegrationStatus.Value);
        }

        if (query.Environment.HasValue)
        {
            baseQuery = baseQuery.Where(x => x.Integration.Environment == query.Environment.Value);
        }

        if (query.FromUtc.HasValue)
        {
            baseQuery = baseQuery.Where(x => x.Integration.CreatedAtUtc >= query.FromUtc.Value);
        }

        if (query.ToUtc.HasValue)
        {
            baseQuery = baseQuery.Where(x => x.Integration.CreatedAtUtc <= query.ToUtc.Value);
        }

        var totalCount = await baseQuery.CountAsync(cancellationToken);

        var isAsc = string.Equals(query.SortDirection, "asc", StringComparison.OrdinalIgnoreCase);
        var sortBy = query.SortBy?.ToLowerInvariant() ?? "createdat";

        baseQuery = sortBy switch
        {
            "merchantname" => isAsc
                ? baseQuery.OrderBy(x => x.Merchant.Name)
                : baseQuery.OrderByDescending(x => x.Merchant.Name),
            "merchantstatus" => isAsc
                ? baseQuery.OrderBy(x => x.Merchant.Status)
                : baseQuery.OrderByDescending(x => x.Merchant.Status),
            "integrationtype" => isAsc
                ? baseQuery.OrderBy(x => x.Integration.IntegrationType)
                : baseQuery.OrderByDescending(x => x.Integration.IntegrationType),
            "status" => isAsc
                ? baseQuery.OrderBy(x => x.Integration.Status)
                : baseQuery.OrderByDescending(x => x.Integration.Status),
            "environment" => isAsc
                ? baseQuery.OrderBy(x => x.Integration.Environment)
                : baseQuery.OrderByDescending(x => x.Integration.Environment),
            _ => isAsc
                ? baseQuery.OrderBy(x => x.Integration.CreatedAtUtc)
                : baseQuery.OrderByDescending(x => x.Integration.CreatedAtUtc)
        };

        var rows = await baseQuery
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new MerchantIntegrationListItemDto(
                x.Integration.Id,
                x.Integration.MerchantId,
                x.Merchant.Name,
                x.Integration.DisplayName,
                x.Integration.IntegrationType,
                x.Integration.Status,
                x.Integration.Environment,
                x.Integration.WebhookUrl,
                x.Integration.CreatedAtUtc,
                x.Integration.UpdatedAtUtc))
            .ToListAsync(cancellationToken);

        var totalPages = (int)Math.Ceiling((double)totalCount / pageSize);

        return new PagedResult<MerchantIntegrationListItemDto>(page, pageSize, totalCount, totalPages, rows);
    }
}
