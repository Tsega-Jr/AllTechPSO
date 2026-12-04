using Microsoft.AspNetCore.Mvc;
using AllTech.Shared.Routing;

using AllTech.Shared.Http;
namespace AllTech.Merchants.Api.Controllers.Developer;

[Route(ApiRoutes.Scopes)]
public class ScopesController : BaseApiController
{
    [HttpGet]
    public IActionResult List() => StatusCode(StatusCodes.Status501NotImplemented);
}