using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Payments.Implementation.Providers.DTOs;
using AllTech.Payments.Implementation.Providers.Interfaces;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Authorization;
using AllTech.Shared.Http;

namespace AllTech.Payments.Api.Controllers.Admin;

[Authorize]
[Route("api/v1/admin")]
public class AdminProvidersController(
    IProviderIntegrationService integrations,
    IMerchantIntegrationService merchantIntegrations,
    IProviderCredentialService credentials,
    IProviderEndpointService endpoints,
    IProviderCapabilityService capabilities,
    IIntegrationHealthService health,
    IAdminPaymentQueryService queries,
    IAdminPaymentCommandService commands) : BaseApiController
{
    [HttpGet("provider-integrations")]
   // [RequiresPermission("providers.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ProviderIntegrationDto>>>> Integrations(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<ProviderIntegrationDto>>.Ok(await integrations.ListAsync(ct)));

    [HttpGet("provider-integrations/{id:guid}")]
    [RequiresPermission("providers.view")]
    public async Task<ActionResult<ApiResponse<ProviderIntegrationDto>>> Integration(Guid id, CancellationToken ct)
    {
        var row = await integrations.GetAsync(id, ct);
        return row is null
            ? NotFound(ApiResponse<ProviderIntegrationDto>.Fail("provider.not_found", "Provider integration was not found."))
            : Ok(ApiResponse<ProviderIntegrationDto>.Ok(row));
    }

    [HttpGet("merchant-integrations")]
    [RequiresPermission("providers.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<MerchantIntegrationDto>>>> MerchantIntegrations([FromQuery] Guid? merchantId, CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<MerchantIntegrationDto>>.Ok(await merchantIntegrations.ListAsync(merchantId, ct)));

    [HttpGet("provider-credentials")]
    [RequiresPermission("providers.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ProviderCredentialDto>>>> Credentials([FromQuery] Guid providerIntegrationId, CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<ProviderCredentialDto>>.Ok(await credentials.ListAsync(providerIntegrationId, ct)));

    [HttpGet("provider-endpoints")]
    [RequiresPermission("providers.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ProviderEndpointDto>>>> Endpoints([FromQuery] Guid providerIntegrationId, CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<ProviderEndpointDto>>.Ok(await endpoints.ListAsync(providerIntegrationId, ct)));

    [HttpGet("provider-capabilities")]
    [RequiresPermission("providers.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ProviderCapabilityDto>>>> Capabilities([FromQuery] Guid providerIntegrationId, CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<ProviderCapabilityDto>>.Ok(await capabilities.ListAsync(providerIntegrationId, ct)));

    [HttpGet("integration-health")]
    [RequiresPermission("integration.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<IntegrationHealthDto>>>> Health(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<IntegrationHealthDto>>.Ok(await health.ListProviderHealthAsync(ct)));

    [HttpGet("routing-rules")]
    [RequiresPermission("providers.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<AdminRoutingRuleDto>>>> Routing(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<AdminRoutingRuleDto>>.Ok(await queries.ListRoutingRulesAsync(ct)));

    [HttpGet("routing-rules/{id:guid}")]
    [RequiresPermission("providers.view")]
    public async Task<ActionResult<ApiResponse<AdminRoutingRuleDto>>> RoutingRule(Guid id, CancellationToken ct)
        => Ok(ApiResponse<AdminRoutingRuleDto>.Ok(await queries.GetRoutingRuleAsync(id, ct)));

    [HttpPost("routing-rules/{id:guid}/publish")]
    [RequiresPermission("providers.configure")]
    public async Task<ActionResult<ApiResponse<AdminRoutingRuleDto>>> Publish(Guid id, [FromBody] AdminReasonRequest? body, CancellationToken ct)
        => Ok(ApiResponse<AdminRoutingRuleDto>.Ok(await commands.PublishRoutingRuleAsync(id, body ?? new(null, null, null), ActorName, ct)));

    [HttpPost("providers/{id:guid}/availability")]
    [RequiresPermission("providers.configure")]
    public async Task<ActionResult<ApiResponse<AdminProviderIntegrationDto>>> Availability(Guid id, [FromBody] AdminProviderAvailabilityRequest body, CancellationToken ct)
        => Ok(ApiResponse<AdminProviderIntegrationDto>.Ok(await commands.SetProviderAvailabilityAsync(id, body, ActorName, ct)));

    [HttpPost("providers/{id:guid}/configuration")]
    [RequiresPermission("providers.configure")]
    public async Task<ActionResult<ApiResponse<AdminProviderIntegrationDto>>> Configuration(Guid id, [FromBody] AdminProviderConfigurationRequest body, CancellationToken ct)
        => Ok(ApiResponse<AdminProviderIntegrationDto>.Ok(await commands.SetProviderConfigurationAsync(id, body, ActorName, ct)));

    [HttpGet("providers/{id:guid}/health")]
    [RequiresPermission("integration.view")]
    public async Task<ActionResult<ApiResponse<IntegrationHealthDto>>> ProviderHealth(Guid id, CancellationToken ct)
        => Ok(ApiResponse<IntegrationHealthDto>.Ok(await health.RunCheckAsync(id, ct)));

    private string ActorName => CurrentActor?.Email is { Length: > 0 } email ? email : CurrentActor?.UserId.ToString() ?? "system";
}
