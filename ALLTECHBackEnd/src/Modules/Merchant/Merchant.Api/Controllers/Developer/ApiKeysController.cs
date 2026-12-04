using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AllTech.Merchants.Implementation.Developer.DTOs;
using AllTech.Merchants.Implementation.Developer.Interfaces;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Authorization;
using AllTech.Shared.Http;
using AllTech.Shared.Routing;

namespace AllTech.Merchants.Api.Controllers.Developer;

[Authorize]
[Route(ApiRoutes.ApiKeys)]
public class ApiKeysController(IApiKeyService apiKeyService) : BaseApiController
{
    /// <summary>
    /// Retrieves the active public and secret API keys for the current merchant in the specified environment (Live or Test).
    /// </summary>
    [HttpGet("me")]
    [HttpGet("/api/v1/merchants/me/api-keys")]
    [RequiresPermission("merchant.apikeys.view")]
    public async Task<ActionResult<ApiResponse<MerchantApiKeyDto>>> GetMyActiveKey(
        [FromQuery] string? environment = "Live",
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var result = await apiKeyService.GetActiveKeyForMerchantAsync(userId, environment, cancellationToken);
        return Ok(ApiResponse<MerchantApiKeyDto>.Ok(result));
    }

    /// <summary>
    /// Regenerates (rotates) the secret API key for the current merchant in the specified environment (Live or Test).
    /// </summary>
    [HttpPost("me/regenerate")]
    [HttpPost("/api/v1/merchants/me/api-keys/regenerate")]
    [RequiresPermission("merchant.apikeys.manage")]
    public async Task<ActionResult<ApiResponse<MerchantApiKeyDto>>> RegenerateMyKey(
        [FromBody] RegenerateMerchantApiKeyRequest? request = null,
        [FromQuery] string? environment = null,
        CancellationToken cancellationToken = default)
    {
        return StatusCode(StatusCodes.Status403Forbidden, ApiResponse<MerchantApiKeyDto>.Fail(
            "api_key.managed_by_platform",
            "API keys are issued by ALL-Tech Payment and cannot be changed from the merchant portal. Contact ALL-Tech Payment support."));
        var env = request?.Environment ?? environment ?? "Live";
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var keyType = request?.KeyType?.ToLowerInvariant();

        MerchantApiKeyDto result;
        if (keyType == "public" || keyType == "publickey")
        {
            result = await apiKeyService.RegeneratePublicKeyForMerchantAsync(userId, env, cancellationToken);
        }
        else
        {
            result = await apiKeyService.RegenerateKeyForMerchantAsync(userId, env, cancellationToken);
        }

        return Ok(ApiResponse<MerchantApiKeyDto>.Ok(result));
    }

    /// <summary>
    /// Regenerates (rotates) the public API key for the current merchant in the specified environment (Live or Test).
    /// </summary>
    [HttpPost("me/regenerate-public")]
    [HttpPost("/api/v1/merchants/me/api-keys/regenerate-public")]
    [RequiresPermission("merchant.apikeys.manage")]
    public async Task<ActionResult<ApiResponse<MerchantApiKeyDto>>> RegenerateMyPublicKey(
        [FromBody] RegenerateMerchantApiKeyRequest? request = null,
        [FromQuery] string? environment = null,
        CancellationToken cancellationToken = default)
    {
        return StatusCode(StatusCodes.Status403Forbidden, ApiResponse<MerchantApiKeyDto>.Fail(
            "api_key.managed_by_platform",
            "API keys are issued by ALL-Tech Payment and cannot be changed from the merchant portal. Contact ALL-Tech Payment support."));
        var env = request?.Environment ?? environment ?? "Live";
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var result = await apiKeyService.RegeneratePublicKeyForMerchantAsync(userId, env, cancellationToken);
        return Ok(ApiResponse<MerchantApiKeyDto>.Ok(result));
    }

    /// <summary>
    /// Lists all active, rotating, and revoked API keys for the current merchant with last used timestamps.
    /// </summary>
    [HttpGet("me/list")]
    [HttpGet("/api/v1/merchants/me/api-keys/list")]
    [RequiresPermission("merchant.apikeys.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<MerchantApiKeyItemDto>>>> ListMyKeys(
        [FromQuery] string? environment = null,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var keys = await apiKeyService.ListMerchantKeysAsync(userId, environment, cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<MerchantApiKeyItemDto>>.Ok(keys));
    }

    /// <summary>
    /// Rotates an existing API key with a grace period configured via the Admin module (during which the old key remains valid).
    /// </summary>
    [HttpPost("me/{id:guid}/rotate")]
    [HttpPost("/api/v1/merchants/me/api-keys/{id:guid}/rotate")]
    [RequiresPermission("merchant.apikeys.manage")]
    public async Task<ActionResult<ApiResponse<MerchantApiKeyDto>>> RotateMyKey(
        Guid id,
        [FromBody] RotateMerchantApiKeyRequest? request = null,
        CancellationToken cancellationToken = default)
    {
        return StatusCode(StatusCodes.Status403Forbidden, ApiResponse<MerchantApiKeyDto>.Fail(
            "api_key.managed_by_platform",
            "API keys are issued by ALL-Tech Payment and cannot be changed from the merchant portal. Contact ALL-Tech Payment support."));
        var req = request ?? new RotateMerchantApiKeyRequest();
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var result = await apiKeyService.RotateMerchantKeyAsync(userId, id, req, cancellationToken);
        return Ok(ApiResponse<MerchantApiKeyDto>.Ok(result));
    }


    /// <summary>
    /// Instantly revokes an API key, preventing any further authentication requests with it.
    /// </summary>
    [HttpPost("me/{id:guid}/revoke")]
    [HttpPost("/api/v1/merchants/me/api-keys/{id:guid}/revoke")]
    [RequiresPermission("merchant.apikeys.manage")]
    public async Task<ActionResult<ApiResponse<MerchantApiKeyItemDto>>> RevokeMyKey(
        Guid id,
        [FromBody] RevokeMerchantApiKeyRequest? request = null,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var result = await apiKeyService.RevokeMerchantKeyAsync(userId, id, request, cancellationToken);
        return Ok(ApiResponse<MerchantApiKeyItemDto>.Ok(result));
    }

    /// <summary>
    /// Lists all API keys associated with an application.
    /// </summary>
    [HttpGet]
    [RequiresPermission("merchant.apikeys.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ApiKeyDto>>>> List(
        [FromQuery] Guid applicationId,
        CancellationToken cancellationToken = default)
    {
        var keys = await apiKeyService.ListAsync(applicationId, cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<ApiKeyDto>>.Ok(keys));
    }

    /// <summary>
    /// Creates a new API key pair for an application.
    /// </summary>
    [HttpPost]
    [RequiresPermission("merchant.apikeys.manage")]
    public async Task<ActionResult<ApiResponse<ApiKeyDto>>> Create(
        [FromBody] CreateApiKeyRequest request,
        CancellationToken cancellationToken = default)
    {
        var key = await apiKeyService.CreateAsync(request, cancellationToken);
        return Ok(ApiResponse<ApiKeyDto>.Ok(key));
    }

    /// <summary>
    /// Rotates an existing API key.
    /// </summary>
    [HttpPost("{id:guid}/rotate")]
    [RequiresPermission("merchant.apikeys.manage")]
    public async Task<ActionResult<ApiResponse<ApiKeyDto>>> Rotate(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var key = await apiKeyService.RotateAsync(new RotateApiKeyRequest(id), cancellationToken);
        return Ok(ApiResponse<ApiKeyDto>.Ok(key));
    }

    /// <summary>
    /// Revokes an API key immediately.
    /// </summary>
    [HttpPost("{id:guid}/revoke")]
    [RequiresPermission("merchant.apikeys.manage")]
    public async Task<ActionResult<ApiResponse<ApiKeyDto>>> Revoke(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var key = await apiKeyService.RevokeAsync(id, cancellationToken);
        return Ok(ApiResponse<ApiKeyDto>.Ok(key));
    }

    /// <summary>
    /// Marks an API key as expired.
    /// </summary>
    [HttpPost("{id:guid}/expire")]
    [RequiresPermission("merchant.apikeys.manage")]
    public async Task<ActionResult<ApiResponse<ApiKeyDto>>> Expire(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var key = await apiKeyService.ExpireAsync(id, cancellationToken);
        return Ok(ApiResponse<ApiKeyDto>.Ok(key));
    }
}