using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Piston.Api.Http;
using Piston.Application.Common;
using Piston.Application.Reselling;
using Piston.Application.Vehicles;
using Piston.Contracts.Reselling;
using Piston.Contracts.Vehicles;
using Piston.Domain.Users;

namespace Piston.Api.Controllers;

/// <summary>Sale, profit per car and the whole portfolio. All numbers are calculated in C# (Domain).</summary>
[ApiController]
[Authorize(Roles = Roles.Owner)]
public sealed class ResellingController : ControllerBase
{
    /// <summary>Marks the car Sold (its history becomes read-only). 409 while a booking holds the car.</summary>
    [HttpPost("api/vehicles/{vehicleId:guid}/sale")]
    [ProducesResponseType<VehicleResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RecordSale(
        Guid vehicleId, RecordSaleRequest r, [FromServices] ICommandHandler<RecordSaleCommand, Result<VehicleDto>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new RecordSaleCommand(vehicleId, r.SalePrice, r.SaleDate, r.SoldTo), ct)).ToActionResult(this, v => Ok(v.ToResponse()));

    [HttpGet("api/vehicles/{vehicleId:guid}/profit")]
    [ProducesResponseType<VehicleProfitResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Profit(Guid vehicleId, [FromServices] IQueryHandler<GetVehicleProfitQuery, Result<VehicleProfitDto>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new GetVehicleProfitQuery(vehicleId), ct)).ToActionResult(this, p => Ok(p.ToResponse()));

    /// <summary>Total invested, sold, realised profit, rental income and stock value at cost.</summary>
    [HttpGet("api/portfolio")]
    [ProducesResponseType<PortfolioResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Portfolio([FromServices] IQueryHandler<GetPortfolioQuery, Result<PortfolioDto>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new GetPortfolioQuery(), ct)).ToActionResult(this, p => Ok(p.ToResponse()));
}
