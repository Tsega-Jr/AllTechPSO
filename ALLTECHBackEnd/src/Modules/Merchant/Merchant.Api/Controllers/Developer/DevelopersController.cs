using Microsoft.AspNetCore.Mvc;
using AllTech.Shared.Routing;

using AllTech.Shared.Http;
namespace AllTech.Merchants.Api.Controllers.Developer;

[Route(ApiRoutes.Developers)]
public class DevelopersController : BaseApiController
{
    [HttpGet]
    public IActionResult List() => StatusCode(StatusCodes.Status501NotImplemented);

    [HttpPost]
    public IActionResult Register() => StatusCode(StatusCodes.Status501NotImplemented);

    [HttpGet("{id:guid}")]
    public IActionResult Get(Guid id) => StatusCode(StatusCodes.Status501NotImplemented);

    [HttpPut("{id:guid}")]
    public IActionResult UpdateProfile(Guid id) => StatusCode(StatusCodes.Status501NotImplemented);

    [HttpPost("{id:guid}/activate")]
    public IActionResult Activate(Guid id) => StatusCode(StatusCodes.Status501NotImplemented);

    [HttpPost("{id:guid}/deactivate")]
    public IActionResult Deactivate(Guid id) => StatusCode(StatusCodes.Status501NotImplemented);
}