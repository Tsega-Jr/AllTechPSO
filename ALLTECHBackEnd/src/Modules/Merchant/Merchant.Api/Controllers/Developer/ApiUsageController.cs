using Microsoft.AspNetCore.Mvc;
using AllTech.Shared.Routing;

using AllTech.Shared.Http;
namespace AllTech.Merchants.Api.Controllers.Developer;

[Route(ApiRoutes.ApiUsage)]
public class ApiUsageController : BaseApiController
{
    [HttpGet("summary")]
    public IActionResult Summary([FromQuery] Guid applicationId) => StatusCode(StatusCodes.Status501NotImplemented);

    [HttpGet]
    public IActionResult List([FromQuery] Guid applicationId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to) => StatusCode(StatusCodes.Status501NotImplemented);
}