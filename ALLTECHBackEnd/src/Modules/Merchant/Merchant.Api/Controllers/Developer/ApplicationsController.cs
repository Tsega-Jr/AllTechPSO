using Microsoft.AspNetCore.Mvc;
using AllTech.Shared.Routing;

using AllTech.Shared.Http;
namespace AllTech.Merchants.Api.Controllers.Developer;

[Route(ApiRoutes.Applications)]
public class ApplicationsController : BaseApiController
{
    [HttpGet]
    public IActionResult List([FromQuery] Guid? developerId) => StatusCode(StatusCodes.Status501NotImplemented);

    [HttpPost]
    public IActionResult Create() => StatusCode(StatusCodes.Status501NotImplemented);

    [HttpGet("{id:guid}")]
    public IActionResult Get(Guid id) => StatusCode(StatusCodes.Status501NotImplemented);

    [HttpPut("{id:guid}")]
    public IActionResult Update(Guid id) => StatusCode(StatusCodes.Status501NotImplemented);

    [HttpPost("{id:guid}/deactivate")]
    public IActionResult Deactivate(Guid id) => StatusCode(StatusCodes.Status501NotImplemented);
}