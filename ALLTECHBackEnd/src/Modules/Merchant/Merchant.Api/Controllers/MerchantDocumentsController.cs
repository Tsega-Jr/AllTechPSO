using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using AllTech.Merchants.Implementation.DTOs;
using AllTech.Merchants.Implementation.Interfaces;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Authorization;
using AllTech.Shared.Http;
using AllTech.Shared.Routing;

namespace AllTech.Merchants.Api.Controllers;

[Authorize]
[Route(ApiRoutes.Merchants)]
public class MerchantDocumentsController(IMerchantDocumentService documentService) : BaseApiController
{
    /// <summary>
    /// Retrieves the dynamic list of merchant document types configured in the Admin module.
    /// </summary>
    [HttpGet("document-types")]
    [HttpGet("me/document-types")]
    [AllowAnonymous]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<MerchantDocumentTypeInfoDto>>>> GetDocumentTypes(CancellationToken cancellationToken)
    {
        var types = await documentService.GetDocumentTypesAsync(cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<MerchantDocumentTypeInfoDto>>.Ok(types));
    }

    /// <summary>
    /// Retrieves the KYB compliance checklist & requirement status for the authenticated merchant.
    /// </summary>
    [HttpGet("me/documents/checklist")]
    [RequiresPermission("merchant.kyc.manage")]
    public async Task<ActionResult<ApiResponse<MerchantKybChecklistDto>>> GetChecklist(CancellationToken cancellationToken)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var checklist = await documentService.GetChecklistAsync(userId, cancellationToken);
        return Ok(ApiResponse<MerchantKybChecklistDto>.Ok(checklist));
    }

    /// <summary>
    /// Checks merchant approval and document verification for live mode.
    /// </summary>
    [HttpGet("me/live-mode-eligibility")]
    public async Task<ActionResult<ApiResponse<bool>>> GetLiveModeEligibility(CancellationToken cancellationToken)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var canAccessLiveMode = await documentService.CanAccessLiveModeAsync(userId, cancellationToken);
        return Ok(ApiResponse<bool>.Ok(canAccessLiveMode));
    }

    /// <summary>
    /// Lists all uploaded compliance documents for the authenticated merchant.
    /// </summary>
    [HttpGet("me/documents")]
    [RequiresPermission("merchant.kyc.manage")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<MerchantDocumentDto>>>> ListMyDocuments(CancellationToken cancellationToken)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var documents = await documentService.ListDocumentsAsync(userId, cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<MerchantDocumentDto>>.Ok(documents));
    }

    /// <summary>
    /// Uploads and attaches a KYB compliance document for the authenticated merchant.
    /// </summary>
    [HttpPost("me/documents")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(15 * 1024 * 1024)]
    [RequiresPermission("merchant.kyc.manage")]
    public async Task<ActionResult<ApiResponse<MerchantDocumentDto>>> Upload(
        [FromForm] string documentType,
        IFormFile file,
        [FromForm] string? remark,
        [FromForm] DateTime? expiresAtUtc,
        CancellationToken cancellationToken)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var result = await documentService.UploadDocumentAsync(userId, documentType, file, remark, expiresAtUtc, cancellationToken);
        return Ok(ApiResponse<MerchantDocumentDto>.Ok(result));
    }

    /// <summary>
    /// Securely downloads or streams a merchant compliance document file.
    /// </summary>
    [HttpGet("me/documents/{documentId:guid}/file")]
    [RequiresPermission("merchant.kyc.manage")]
    public async Task<IActionResult> DownloadFile(
        Guid documentId,
        [FromQuery] bool inline = false,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var (stream, contentType, fileName) = await documentService.DownloadDocumentAsync(userId, documentId, cancellationToken);
        if (inline)
        {
            return File(stream, contentType);
        }
        return File(stream, contentType, fileName);
    }

    /// <summary>
    /// Deletes a pending or rejected document.
    /// </summary>
    [HttpDelete("me/documents/{documentId:guid}")]
    [RequiresPermission("merchant.kyc.manage")]
    public async Task<ActionResult<ApiResponse<string>>> Delete(Guid documentId, CancellationToken cancellationToken)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        await documentService.DeleteDocumentAsync(userId, documentId, cancellationToken);
        return Ok(ApiResponse<string>.Ok("Document removed successfully."));
    }

    /// <summary>
    /// Lists all documents for a specific merchant (for internal staff/compliance review).
    /// </summary>
    [HttpGet("{merchantId:guid}/documents")]
    [RequiresPermission("merchants.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<MerchantDocumentDto>>>> ListForStaff(Guid merchantId, CancellationToken cancellationToken)
    {
        var documents = await documentService.ListMerchantDocumentsForStaffAsync(merchantId, cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<MerchantDocumentDto>>.Ok(documents));
    }

    /// <summary>
    /// Retrieves the KYB compliance checklist & requirement status for a merchant by merchant ID (for admin/compliance review).
    /// </summary>
    [HttpGet("{merchantId:guid}/documents/checklist")]
    [RequiresPermission("merchants.view")]
    public async Task<ActionResult<ApiResponse<MerchantKybChecklistDto>>> GetChecklistForStaff(
        Guid merchantId,
        CancellationToken cancellationToken)
    {
        var checklist = await documentService.GetChecklistByMerchantIdAsync(merchantId, cancellationToken);
        return Ok(ApiResponse<MerchantKybChecklistDto>.Ok(checklist));
    }

    /// <summary>
    /// Securely downloads a merchant compliance document file by merchant ID and document ID (for staff/compliance).
    /// </summary>
    [HttpGet("{merchantId:guid}/documents/{documentId:guid}/file")]
    [RequiresPermission("merchants.view")]
    public async Task<IActionResult> DownloadFileForStaff(
        Guid merchantId,
        Guid documentId,
        CancellationToken cancellationToken)
    {
        var (stream, contentType, fileName) = await documentService.DownloadDocumentForStaffAsync(merchantId, documentId, cancellationToken);
        return File(stream, contentType, fileName);
    }

    /// <summary>
    /// Reviews and verifies/rejects a merchant document during compliance review.
    /// </summary>
    [HttpPut("{merchantId:guid}/documents/{documentId:guid}/review")]
    [RequiresPermission("merchants.approve")]
    public async Task<ActionResult<ApiResponse<MerchantDocumentDto>>> Review(
        Guid merchantId,
        Guid documentId,
        [FromBody] ReviewMerchantDocumentRequest request,
        CancellationToken cancellationToken)
    {
        var reviewerUserId = CurrentActor?.UserId ?? Guid.Empty;
        var result = await documentService.ReviewDocumentAsync(merchantId, documentId, request, reviewerUserId, cancellationToken);
        return Ok(ApiResponse<MerchantDocumentDto>.Ok(result));
    }

    /// <summary>
    /// Retrieves the global configurable KYB document requirement rules (ready for Admin Portal configuration).
    /// </summary>
    [HttpGet("kyb-requirements/config")]
    [RequiresPermission("merchants.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<KybDocumentRequirementConfigDto>>>> GetRequirementsConfig(CancellationToken cancellationToken)
    {
        var config = await documentService.GetConfiguredRequirementsAsync(cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<KybDocumentRequirementConfigDto>>.Ok(config));
    }

    /// <summary>
    /// Configures the required KYB documents from the Admin Portal.
    /// </summary>
    [HttpPut("kyb-requirements/config")]
    [RequiresPermission("merchants.edit")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<KybDocumentRequirementConfigDto>>>> UpdateRequirementsConfig(
        [FromBody] UpdateKybDocumentRequirementsRequest request,
        CancellationToken cancellationToken)
    {
        var config = await documentService.UpdateConfiguredRequirementsAsync(request, cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<KybDocumentRequirementConfigDto>>.Ok(config));
    }
}
