using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Piston.Api.Http;
using Piston.Application.Common;
using Piston.Application.Vehicles;
using Piston.Contracts.Vehicles;
using Piston.Domain.Users;

namespace Piston.Api.Controllers;

/// <summary>
/// The signed-in owner's cars. Phase 2 has create/list/get (enough to prove data isolation);
/// update, delete, sale and status arrive in Phase 3.
/// </summary>
[ApiController]
[Route("api/vehicles")]
[Authorize(Roles = Roles.Owner)]
public sealed class VehiclesController : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<VehicleResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(
        [FromServices] IQueryHandler<ListVehiclesQuery, Result<IReadOnlyList<VehicleDto>>> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new ListVehiclesQuery(), cancellationToken);
        return result.ToActionResult(this, list => Ok(list.Select(v => v.ToResponse()).ToList()));
    }

    /// <summary>One car. Returns 404 both when it does not exist and when it belongs to someone else.</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<VehicleResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(
        Guid id,
        [FromServices] IQueryHandler<GetVehicleQuery, Result<VehicleDto>> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new GetVehicleQuery(id), cancellationToken);
        return result.ToActionResult(this, v => Ok(v.ToResponse()));
    }

    [HttpPost]
    [ProducesResponseType<VehicleResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create(
        CreateVehicleRequest request,
        [FromServices] ICommandHandler<CreateVehicleCommand, Result<VehicleDto>> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(request.ToCommand(), cancellationToken);
        return result.ToActionResult(this, v => CreatedAtAction(nameof(Get), new { id = v.Id }, v.ToResponse()));
    }
}
