using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Piston.Api.Http;
using Piston.Application.Common;
using Piston.Application.ReferenceData;
using Piston.Contracts.ReferenceData;

namespace Piston.Api.Controllers;

/// <summary>Pick lists for forms (makes and models seeded for Pakistan).</summary>
[ApiController]
[Route("api/reference")]
[Authorize]
public sealed class ReferenceDataController : ControllerBase
{
    [HttpGet("makes")]
    [ProducesResponseType<IReadOnlyList<MakeResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Makes(
        [FromServices] IQueryHandler<ListMakesQuery, Result<IReadOnlyList<MakeDto>>> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new ListMakesQuery(), cancellationToken);
        return result.ToActionResult(this, makes => Ok(makes.Select(m => m.ToResponse()).ToList()));
    }
}
