using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AllTech.Admin.Api.Security;
using AllTech.Admin.Implementation.Interfaces;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Authorization;
using AllTech.Shared.Exceptions;
using AllTech.Shared.Http;

namespace AllTech.Admin.Api.Controllers;

[ApiController]
[Authorize]
public class MerchantConfigurationController(IMerchantConfigurationService configService) : BaseApiController
{
    // ── Category A: Merchant Settings ──────────────────────────────────────

    [HttpGet("api/v1/admin/merchants/{id:guid}/settings")]
    [HttpGet("api/v1/merchants/{id:guid}/settings")]
    [RequiresPermission("merchants.view")]
    public async Task<ActionResult<ApiResponse<MerchantSettingsDto?>>> GetSettings(
        Guid id,
        CancellationToken ct)
    {
        var settings = await configService.GetCurrentSettingsAsync(id, ct);
        return Ok(ApiResponse<MerchantSettingsDto?>.Ok(settings));
    }

    [HttpPut("api/v1/admin/merchants/{id:guid}/settings")]
    [HttpPut("api/v1/merchants/{id:guid}/settings")]
    [RequiresPermission("merchants.edit")]
    public async Task<ActionResult<ApiResponse<MerchantSettingsDto>>> SubmitSettings(
        Guid id,
        [FromBody] SubmitMerchantSettingsRequest request,
        CancellationToken ct)
    {
        var actor = CurrentActor!;
        var result = await configService.SubmitSettingsAsync(id, actor.UserId, request, ct);
        return Ok(ApiResponse<MerchantSettingsDto>.Ok(result));
    }

    [HttpGet("api/v1/admin/merchants/{id:guid}/settings/versions")]
    [HttpGet("api/v1/merchants/{id:guid}/settings/versions")]
    [RequiresPermission("merchants.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<MerchantSettingsDto>>>> GetVersions(
        Guid id,
        CancellationToken ct)
    {
        var versions = await configService.GetSettingsVersionsAsync(id, ct);
        return Ok(ApiResponse<IReadOnlyList<MerchantSettingsDto>>.Ok(versions));
    }

    [HttpPost("api/v1/admin/merchants/{id:guid}/settings/{versionId:guid}/approve")]
    [HttpPost("api/v1/merchants/{id:guid}/settings/{versionId:guid}/approve")]
    [RequiresPermission("merchants.approve")]
    public async Task<ActionResult<ApiResponse<MerchantSettingsDto>>> ApproveSettings(
        Guid id,
        Guid versionId,
        [FromBody] ApproveMerchantSettingsRequest? request,
        CancellationToken ct)
    {
        var actor = CurrentActor!;
        var result = await configService.ApproveSettingsAsync(id, versionId, actor.UserId, request?.Reason, ct);
        return Ok(ApiResponse<MerchantSettingsDto>.Ok(result));
    }

    // ── Platform Options & Catalogs ────────────────────────────────────────

    [HttpGet("api/v1/admin/configuration/options")]
    [HttpGet("api/v1/configuration/options")]
    [RequiresPermission("merchants.view")]
    public async Task<ActionResult<ApiResponse<PlatformConfigurationOptionsDto>>> GetOptions(CancellationToken ct)
    {
        var options = await configService.GetOptionsAsync(ct);
        return Ok(ApiResponse<PlatformConfigurationOptionsDto>.Ok(options));
    }

    // ── Category B: Document Requirements ──────────────────────────────────

    [HttpGet("api/v1/admin/merchants/{id:guid}/document-requirements")]
    [RequiresPermission("merchants.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<MerchantDocumentRequirementDto>>>> GetDocumentRequirementsAdmin(
        Guid id,
        CancellationToken ct)
    {
        var requirements = await configService.GetMerchantDocumentRequirementsAsync(id, ct);
        return Ok(ApiResponse<IReadOnlyList<MerchantDocumentRequirementDto>>.Ok(requirements));
    }

    // Service-to-service only (Merchant.Api). No JWT; callers must send X-Internal-Key.
    [HttpGet("api/v1/merchants/{id:guid}/document-requirements")]
    [AllowAnonymous]
    public async Task<IActionResult> GetDocumentRequirements(
        Guid id,
        [FromServices] IConfiguration configuration,
        [FromServices] IHostEnvironment environment,
        CancellationToken ct)
    {
        if (InternalApiKey.RejectIfUnauthorized(Request, configuration, environment) is { } rejected)
            return rejected;

        var requirements = await configService.GetMerchantDocumentRequirementsAsync(id, ct);
        return Ok(ApiResponse<IReadOnlyList<MerchantDocumentRequirementDto>>.Ok(requirements));
    }

    // ── Merchant Integration Endpoint (Section 4.2) ────────────────────────

    [HttpGet("api/v1/merchant-integrations/configuration")]
    [HttpGet("api/v1/merchant-integrations/me/configuration")]
    public async Task<ActionResult<ApiResponse<MerchantIntegrationConfigurationDto>>> GetMerchantIntegrationConfiguration(
        CancellationToken ct)
    {
        var merchantId = ResolveMerchantIdFromClaims();
        if (merchantId is null || merchantId == Guid.Empty)
        {
            throw new DomainException(403, "merchant.unauthorized", "Authenticated identity is not associated with an authorized merchant account.");
        }

        var config = await configService.GetMerchantIntegrationConfigurationAsync(merchantId.Value, ct);
        return Ok(ApiResponse<MerchantIntegrationConfigurationDto>.Ok(config));
    }

    private Guid? ResolveMerchantIdFromClaims()
    {
        // Check for merchant_id claim
        var merchantClaim = User.FindFirstValue("merchant_id")
            ?? User.FindFirstValue("merchantId")
            ?? User.FindFirstValue("MerchantId");

        if (Guid.TryParse(merchantClaim, out var mId))
        {
            return mId;
        }

        // If sub matches a merchant user or actor has a specific merchant scope
        var subClaim = User.FindFirstValue(JwtRegisteredClaimNames.Sub)
            ?? User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (Guid.TryParse(subClaim, out var subId))
        {
            return subId;
        }

        return null;
    }
}
