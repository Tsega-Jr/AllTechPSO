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

/// <summary>
/// Implements APIs 8 (List Merchant Risk Cases) and 9 (Submit Evidence).
///
/// Evidence files are stored on the local server filesystem under the
/// path configured by AllTech_EVIDENCE_PATH (default: /app/evidence).
/// The stored path is never returned to clients — only file metadata is.
/// </summary>
public class RiskCaseService : IRiskCaseService
{
    private readonly PaymentDbContext _dbContext;
    private readonly ILogger<RiskCaseService> _logger;

    private static readonly long MaxFileSizeBytes = 10 * 1024 * 1024; // 10 MB

    private static readonly HashSet<string> AllowedMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "application/pdf",
        "image/png",
        "image/jpeg",
        "image/jpg",
        "image/gif",
        "text/plain",
        "application/msword",
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document"
    };

    public RiskCaseService(
        PaymentDbContext dbContext,
        ILogger<RiskCaseService> logger)
    {
        _dbContext = dbContext;
        _logger = logger;
    }

    public async Task<PagedResult<RiskCaseDto>> GetMerchantCasesAsync(
        Guid merchantId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _dbContext.RiskCases
            .AsNoTracking()
            .Include(c => c.Evidences)
            .Where(c => c.MerchantId == merchantId);

        var totalCount = await query.CountAsync(cancellationToken);
        var totalPages = (int)Math.Ceiling(totalCount / (double)pageSize);

        var cases = await query
            .OrderByDescending(c => c.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<RiskCaseDto>(
            page, pageSize, totalCount, totalPages,
            cases.Select(ToDto).ToList());
    }

    public async Task<RiskCaseDto> GetCaseByIdAsync(
        Guid caseId,
        Guid merchantId,
        CancellationToken cancellationToken = default)
    {
        var riskCase = await _dbContext.RiskCases
            .AsNoTracking()
            .Include(c => c.Evidences)
            .FirstOrDefaultAsync(c => c.Id == caseId, cancellationToken)
            ?? throw new DomainException(StatusCodes.Status404NotFound,
                "risk_case.not_found",
                $"Risk case '{caseId}' was not found.");

        if (riskCase.MerchantId != merchantId)
            throw new DomainException(StatusCodes.Status403Forbidden,
                "risk_case.access_denied",
                "You do not have access to this risk case.");

        return ToDto(riskCase);
    }

    public async Task<RiskEvidenceDto> SubmitEvidenceAsync(
        Guid caseId,
        Guid merchantId,
        IFormFile file,
        CancellationToken cancellationToken = default)
    {
        // ── 1. Validate and load the case with ownership check ──────────
        var riskCase = await _dbContext.RiskCases
            .FirstOrDefaultAsync(c => c.Id == caseId, cancellationToken)
            ?? throw new DomainException(StatusCodes.Status404NotFound,
                "risk_case.not_found",
                $"Risk case '{caseId}' was not found.");

        if (riskCase.MerchantId != merchantId)
            throw new DomainException(StatusCodes.Status403Forbidden,
                "risk_case.access_denied",
                "You do not have access to this risk case.");

        if (riskCase.Status is "resolved" or "closed")
            throw new DomainException(StatusCodes.Status409Conflict,
                "risk_case.closed",
                "Evidence cannot be submitted to a resolved or closed case.");

        // ── 2. Validate the uploaded file ────────────────────────────────
        if (file is null || file.Length == 0)
            throw new DomainException(StatusCodes.Status400BadRequest,
                "evidence.file_required",
                "An evidence file is required.");

        if (file.Length > MaxFileSizeBytes)
            throw new DomainException(StatusCodes.Status400BadRequest,
                "evidence.file_too_large",
                $"Evidence file must not exceed {MaxFileSizeBytes / (1024 * 1024)} MB.");

        var mimeType = file.ContentType?.Trim() ?? "application/octet-stream";
        if (!AllowedMimeTypes.Contains(mimeType))
            throw new DomainException(StatusCodes.Status400BadRequest,
                "evidence.unsupported_type",
                $"File type '{mimeType}' is not supported. Accepted types: PDF, PNG, JPG, GIF, TXT, DOC, DOCX.");

        // ── 3. Determine storage path ────────────────────────────────────
        var basePath = Environment.GetEnvironmentVariable("AllTech_EVIDENCE_PATH")
                       ?? Path.Combine(AppContext.BaseDirectory, "evidence");
        var caseDir = Path.Combine(basePath, caseId.ToString("N"));
        Directory.CreateDirectory(caseDir);

        var safeFileName = $"{Guid.NewGuid():N}_{Path.GetFileName(file.FileName)}";
        var storedPath = Path.Combine(caseDir, safeFileName);

        // ── 4. Save file to disk ─────────────────────────────────────────
        try
        {
            await using var stream = new FileStream(storedPath, FileMode.Create, FileAccess.Write);
            await file.CopyToAsync(stream, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Failed to write evidence file for case {CaseId} to path {Path}",
                caseId, storedPath);
            throw new DomainException(StatusCodes.Status500InternalServerError,
                "evidence.storage_failed",
                "Failed to save evidence file. Please try again.");
        }

        // ── 5. Persist evidence record ───────────────────────────────────
        var evidence = new RiskEvidence
        {
            RiskCaseId = caseId,
            SubmittedByMerchantId = merchantId,
            FileName = Path.GetFileName(file.FileName),
            StoredPath = storedPath,  // internal only — never returned to client
            MimeType = mimeType,
            FileSizeBytes = file.Length,
            SubmittedAtUtc = DateTime.UtcNow
        };

        _dbContext.RiskEvidences.Add(evidence);

        // Advance case to under_review if it was open
        if (riskCase.Status == "open")
        {
            riskCase.Status = "under_review";
            riskCase.UpdatedAtUtc = DateTime.UtcNow;
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation(
            "Evidence {EvidenceId} submitted for case {CaseId} by merchant {MerchantId} ({FileName}, {Bytes} bytes)",
            evidence.Id, caseId, merchantId, evidence.FileName, evidence.FileSizeBytes);

        return ToEvidenceDto(evidence);
    }

    // ── Mapping helpers ──────────────────────────────────────────────────

    private static RiskCaseDto ToDto(RiskCase c) => new(
        c.Id,
        c.MerchantId,
        c.PaymentIntentId,
        c.CaseType,
        c.Status,
        c.Description,
        c.DeadlineUtc,
        c.ResolutionNote,
        c.ResolvedAtUtc,
        c.Evidences
            .OrderBy(e => e.SubmittedAtUtc)
            .Select(ToEvidenceDto)
            .ToList(),
        c.CreatedAtUtc);

    private static RiskEvidenceDto ToEvidenceDto(RiskEvidence e) => new(
        e.Id,
        e.RiskCaseId,
        e.FileName,
        e.MimeType,
        e.FileSizeBytes,
        e.SubmittedAtUtc);
}
