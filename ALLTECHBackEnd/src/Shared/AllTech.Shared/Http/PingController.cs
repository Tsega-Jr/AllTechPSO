using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AllTech.Shared.Routing;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Health;

namespace AllTech.Shared.Http;

[AllowAnonymous]
[Route(ApiRoutes.Ping)]
public class PingController(IHealthService healthService) : BaseApiController
{
    /// <summary>
    /// Service fingerprint / smoke-test endpoint.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<ApiResponse<PingResponse>>> Get(CancellationToken cancellationToken)
    {
        var ping = await healthService.GetPingAsync(cancellationToken);
        return Ok(ApiResponse<PingResponse>.Ok(ping));
    }
}