using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Piston.Api.Http;
using Piston.Application.Common;
using Piston.Application.Records;
using Piston.Contracts.Records;
using Piston.Domain.Users;

namespace Piston.Api.Controllers;

/// <summary>
/// Odometer readings, fuel fills, services (with part lines) and expenses of one car.
/// Lists and adds hang off the car (api/vehicles/{id}/...); edits and deletes address the record
/// (api/records/{type}/{recordId}). A sold car returns 409 on any change.
/// </summary>
[ApiController]
[Authorize(Roles = Roles.Owner)]
public sealed class RecordsController : ControllerBase
{
    // ---- Odometer ----

    [HttpGet("api/vehicles/{vehicleId:guid}/odometer")]
    [ProducesResponseType<IReadOnlyList<OdometerReadingResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListOdometer(
        Guid vehicleId,
        [FromServices] IQueryHandler<ListOdometerQuery, Result<IReadOnlyList<OdometerReadingDto>>> handler,
        CancellationToken ct) =>
        (await handler.HandleAsync(new ListOdometerQuery(vehicleId), ct)).ToActionResult(this, l => Ok(l.Select(r => r.ToResponse()).ToList()));

    /// <summary>A reading lower than the previous one is saved but flagged (IsFlagged = true).</summary>
    [HttpPost("api/vehicles/{vehicleId:guid}/odometer")]
    [ProducesResponseType<OdometerReadingResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> AddOdometer(
        Guid vehicleId,
        AddOdometerReadingRequest request,
        [FromServices] ICommandHandler<AddOdometerReadingCommand, Result<OdometerReadingDto>> handler,
        CancellationToken ct) =>
        (await handler.HandleAsync(new AddOdometerReadingCommand(vehicleId, request.ReadingKm, request.Date), ct))
        .ToActionResult(this, r => StatusCode(StatusCodes.Status201Created, r.ToResponse()));

    /// <summary>Fix a manual reading (typo). Readings made by a fuel, service or rental record return 409: edit that record.</summary>
    [HttpPut("api/records/odometer/{readingId:guid}")]
    [ProducesResponseType<OdometerReadingResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateOdometer(
        Guid readingId,
        AddOdometerReadingRequest request,
        [FromServices] ICommandHandler<UpdateOdometerReadingCommand, Result<OdometerReadingDto>> handler,
        CancellationToken ct) =>
        (await handler.HandleAsync(new UpdateOdometerReadingCommand(readingId, request.ReadingKm, request.Date), ct))
        .ToActionResult(this, r => Ok(r.ToResponse()));

    /// <summary>Delete a manual reading. The rest are re-flagged and the car's odometer becomes the highest one left.</summary>
    [HttpDelete("api/records/odometer/{readingId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteOdometer(
        Guid readingId,
        [FromServices] ICommandHandler<DeleteOdometerReadingCommand, Result> handler,
        CancellationToken ct) =>
        (await handler.HandleAsync(new DeleteOdometerReadingCommand(readingId), ct)).ToActionResult(this);

    // ---- Fuel ----

    [HttpGet("api/vehicles/{vehicleId:guid}/fuel")]
    [ProducesResponseType<IReadOnlyList<FuelEntryResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListFuel(
        Guid vehicleId,
        [FromServices] IQueryHandler<ListFuelQuery, Result<IReadOnlyList<FuelEntryDto>>> handler,
        CancellationToken ct) =>
        (await handler.HandleAsync(new ListFuelQuery(vehicleId), ct)).ToActionResult(this, l => Ok(l.Select(r => r.ToResponse()).ToList()));

    [HttpPost("api/vehicles/{vehicleId:guid}/fuel")]
    [ProducesResponseType<FuelEntryResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> AddFuel(
        Guid vehicleId,
        FuelEntryRequest request,
        [FromServices] ICommandHandler<AddFuelEntryCommand, Result<FuelEntryDto>> handler,
        CancellationToken ct) =>
        (await handler.HandleAsync(request.ToAddCommand(vehicleId), ct))
        .ToActionResult(this, r => StatusCode(StatusCodes.Status201Created, r.ToResponse()));

    [HttpPut("api/records/fuel/{recordId:guid}")]
    [ProducesResponseType<FuelEntryResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateFuel(
        Guid recordId,
        FuelEntryRequest request,
        [FromServices] ICommandHandler<UpdateFuelEntryCommand, Result<FuelEntryDto>> handler,
        CancellationToken ct) =>
        (await handler.HandleAsync(request.ToUpdateCommand(recordId), ct)).ToActionResult(this, r => Ok(r.ToResponse()));

    // ---- Services ----

    [HttpGet("api/vehicles/{vehicleId:guid}/services")]
    [ProducesResponseType<IReadOnlyList<ServiceRecordResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListServices(
        Guid vehicleId,
        [FromServices] IQueryHandler<ListServicesQuery, Result<IReadOnlyList<ServiceRecordDto>>> handler,
        CancellationToken ct) =>
        (await handler.HandleAsync(new ListServicesQuery(vehicleId), ct)).ToActionResult(this, l => Ok(l.Select(r => r.ToResponse()).ToList()));

    [HttpPost("api/vehicles/{vehicleId:guid}/services")]
    [ProducesResponseType<ServiceRecordResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> AddService(
        Guid vehicleId,
        ServiceRecordRequest request,
        [FromServices] ICommandHandler<AddServiceRecordCommand, Result<ServiceRecordDto>> handler,
        CancellationToken ct) =>
        (await handler.HandleAsync(request.ToAddCommand(vehicleId), ct))
        .ToActionResult(this, r => StatusCode(StatusCodes.Status201Created, r.ToResponse()));

    [HttpPut("api/records/services/{recordId:guid}")]
    [ProducesResponseType<ServiceRecordResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateService(
        Guid recordId,
        ServiceRecordRequest request,
        [FromServices] ICommandHandler<UpdateServiceRecordCommand, Result<ServiceRecordDto>> handler,
        CancellationToken ct) =>
        (await handler.HandleAsync(request.ToUpdateCommand(recordId), ct)).ToActionResult(this, r => Ok(r.ToResponse()));

    // ---- Expenses ----

    [HttpGet("api/vehicles/{vehicleId:guid}/expenses")]
    [ProducesResponseType<IReadOnlyList<ExpenseResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListExpenses(
        Guid vehicleId,
        [FromServices] IQueryHandler<ListExpensesQuery, Result<IReadOnlyList<ExpenseDto>>> handler,
        CancellationToken ct) =>
        (await handler.HandleAsync(new ListExpensesQuery(vehicleId), ct)).ToActionResult(this, l => Ok(l.Select(r => r.ToResponse()).ToList()));

    [HttpPost("api/vehicles/{vehicleId:guid}/expenses")]
    [ProducesResponseType<ExpenseResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> AddExpense(
        Guid vehicleId,
        ExpenseRequest request,
        [FromServices] ICommandHandler<AddExpenseCommand, Result<ExpenseDto>> handler,
        CancellationToken ct) =>
        (await handler.HandleAsync(request.ToAddCommand(vehicleId), ct))
        .ToActionResult(this, r => StatusCode(StatusCodes.Status201Created, r.ToResponse()));

    [HttpPut("api/records/expenses/{recordId:guid}")]
    [ProducesResponseType<ExpenseResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateExpense(
        Guid recordId,
        ExpenseRequest request,
        [FromServices] ICommandHandler<UpdateExpenseCommand, Result<ExpenseDto>> handler,
        CancellationToken ct) =>
        (await handler.HandleAsync(request.ToUpdateCommand(recordId), ct)).ToActionResult(this, r => Ok(r.ToResponse()));

    // ---- Delete any kind ----

    /// <summary>type = fuel, services or expenses. Attached documents stay on the car, unattached.</summary>
    [HttpDelete("api/records/{type}/{recordId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(
        string type,
        Guid recordId,
        [FromServices] ICommandHandler<DeleteRecordCommand, Result> handler,
        CancellationToken ct)
    {
        RecordKind? kind = type.ToLowerInvariant() switch
        {
            "fuel" => RecordKind.Fuel,
            "services" => RecordKind.Service,
            "expenses" => RecordKind.Expense,
            _ => null,
        };

        return kind is null
            ? NotFound()
            : (await handler.HandleAsync(new DeleteRecordCommand(kind.Value, recordId), ct)).ToActionResult(this);
    }
}
