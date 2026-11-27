using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Piston.Api.Http;
using Piston.Application.Common;
using Piston.Application.Costs;
using Piston.Application.Documents;
using Piston.Application.Timeline;
using Piston.Application.Vehicles;
using Piston.Contracts.Documents;
using Piston.Contracts.Vehicles;
using Piston.Domain.Users;
using DV = Piston.Domain.Vehicles;

namespace Piston.Api.Controllers;

/// <summary>
/// The signed-in owner's cars, with their timeline, cost summary and documents.
/// Every action returns 404 both for a missing car and for someone else's car.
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

    /// <summary>Edit the profile. 409 when the car is sold (its history is read-only).</summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType<VehicleResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(
        Guid id,
        UpdateVehicleRequest request,
        [FromServices] ICommandHandler<UpdateVehicleCommand, Result<VehicleDto>> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(request.ToCommand(id), cancellationToken);
        return result.ToActionResult(this, v => Ok(v.ToResponse()));
    }

    /// <summary>Deletes the car with all its records and files.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(
        Guid id,
        [FromServices] ICommandHandler<DeleteVehicleCommand, Result> handler,
        CancellationToken cancellationToken) =>
        (await handler.HandleAsync(new DeleteVehicleCommand(id), cancellationToken)).ToActionResult(this);

    /// <summary>Owned, InPreparation, ForSale or AvailableForRent. Sold and Rented come from a sale and a booking.</summary>
    [HttpPut("{id:guid}/status")]
    [ProducesResponseType<VehicleResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ChangeStatus(
        Guid id,
        ChangeVehicleStatusRequest request,
        [FromServices] ICommandHandler<ChangeVehicleStatusCommand, Result<VehicleDto>> handler,
        CancellationToken cancellationToken)
    {
        var command = new ChangeVehicleStatusCommand(id, ContractMapping.MapEnum<VehicleStatus, DV.VehicleStatus>(request.Status));
        var result = await handler.HandleAsync(command, cancellationToken);
        return result.ToActionResult(this, v => Ok(v.ToResponse()));
    }

    /// <summary>Upload the car's photo (JPEG, PNG, WebP or HEIC, up to 10 MB). The response carries a signed PhotoUrl.</summary>
    [HttpPut("{id:guid}/photo")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(UploadLimits.RequestBytes)]
    [ProducesResponseType<VehicleResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> SetPhoto(
        Guid id,
        IFormFile file,
        [FromServices] ICommandHandler<SetVehiclePhotoCommand, Result<VehicleDto>> handler,
        CancellationToken cancellationToken)
    {
        await using var stream = file.OpenReadStream();
        var command = new SetVehiclePhotoCommand(id, file.FileName, file.ContentType, file.Length, stream);
        var result = await handler.HandleAsync(command, cancellationToken);
        return result.ToActionResult(this, v => Ok(v.ToResponse()));
    }

    /// <summary>Every record of the car, newest first, with evidence labels.</summary>
    [HttpGet("{id:guid}/timeline")]
    [ProducesResponseType<IReadOnlyList<TimelineEntryResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Timeline(
        Guid id,
        [FromServices] IQueryHandler<GetTimelineQuery, Result<IReadOnlyList<TimelineEntryDto>>> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new GetTimelineQuery(id), cancellationToken);
        return result.ToActionResult(this, list => Ok(list.Select(e => e.ToResponse()).ToList()));
    }

    /// <summary>Total cost, cost/km, fuel economy and monthly spend (cached for 2 minutes, cleared by any record change).</summary>
    [HttpGet("{id:guid}/cost-summary")]
    [ProducesResponseType<CostSummaryResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CostSummary(
        Guid id,
        [FromServices] IQueryHandler<GetCostSummaryQuery, Result<CostSummaryDto>> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new GetCostSummaryQuery(id), cancellationToken);
        return result.ToActionResult(this, c => Ok(c.ToResponse()));
    }

    [HttpGet("{id:guid}/documents")]
    [ProducesResponseType<IReadOnlyList<DocumentResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Documents(
        Guid id,
        [FromServices] IQueryHandler<ListDocumentsQuery, Result<IReadOnlyList<DocumentDto>>> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new ListDocumentsQuery(id), cancellationToken);
        return result.ToActionResult(this, list => Ok(list.Select(d => d.ToResponse()).ToList()));
    }
}

public static class UploadLimits
{
    /// <summary>10 MB file + room for the multipart envelope.</summary>
    public const long RequestBytes = 11 * 1024 * 1024;
}
