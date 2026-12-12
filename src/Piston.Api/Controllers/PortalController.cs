using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Piston.Api.Http;
using Piston.Application.Common;
using Piston.Application.Rentals;
using Piston.Contracts.Documents;
using Piston.Contracts.Rentals;
using Piston.Domain.Users;

namespace Piston.Api.Controllers;

/// <summary>
/// The customer's side: browse cars that are open for rent, ask to rent one, pay (mock gateway) and download receipts.
/// A customer only ever sees their own bookings.
/// </summary>
[ApiController]
[Route("api/portal")]
[Authorize(Roles = Roles.Customer)]
public sealed class PortalController : ControllerBase
{
    [HttpGet("cars")]
    [ProducesResponseType<IReadOnlyList<RentableCarResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Cars([FromQuery] string? search, [FromQuery] string? city,
        [FromServices] IQueryHandler<ListRentableCarsQuery, Result<IReadOnlyList<RentableCarDto>>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new ListRentableCarsQuery(search, city), ct)).ToActionResult(this, l => Ok(l.Select(c => c.ToResponse()).ToList()));

    [HttpGet("cars/{id:guid}")]
    [ProducesResponseType<RentableCarResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Car(Guid id, [FromServices] IQueryHandler<GetRentableCarQuery, Result<RentableCarDto>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new GetRentableCarQuery(id), ct)).ToActionResult(this, c => Ok(c.ToResponse()));

    [HttpGet("bookings")]
    [ProducesResponseType<IReadOnlyList<MyBookingResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Bookings([FromServices] IQueryHandler<ListMyBookingsQuery, Result<IReadOnlyList<MyBookingDto>>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new ListMyBookingsQuery(), ct)).ToActionResult(this, l => Ok(l.Select(b => b.ToResponse()).ToList()));

    [HttpGet("bookings/{id:guid}")]
    [ProducesResponseType<MyBookingResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Booking(Guid id, [FromServices] IQueryHandler<GetMyBookingQuery, Result<MyBookingDto>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new GetMyBookingQuery(id), ct)).ToActionResult(this, b => Ok(b.ToResponse()));

    /// <summary>Ask to rent a car. 409 booking_overlap when the days are taken; 400 when the profile is incomplete.</summary>
    [HttpPost("bookings")]
    [ProducesResponseType<MyBookingResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RequestBooking(RequestBookingRequest r, [FromServices] ICommandHandler<RequestBookingCommand, Result<MyBookingDto>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new RequestBookingCommand(r.VehicleId, r.StartDate, r.EndDate), ct))
        .ToActionResult(this, b => CreatedAtAction(nameof(Booking), new { id = b.Booking.Id }, b.ToResponse()));

    [HttpPost("bookings/{id:guid}/cancel")]
    [ProducesResponseType<MyBookingResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Cancel(Guid id, [FromServices] ICommandHandler<CancelMyBookingCommand, Result<MyBookingDto>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new CancelMyBookingCommand(id), ct)).ToActionResult(this, b => Ok(b.ToResponse()));

    /// <summary>Pay through the mock gateway. 409 payment_declined for the test card ending 0002.</summary>
    [HttpPost("bookings/{id:guid}/pay")]
    [ProducesResponseType<MyBookingResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Pay(Guid id, PayRequest r, [FromServices] ICommandHandler<PayBookingCommand, Result<MyBookingDto>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(r.ToCommand(id), ct)).ToActionResult(this, b => Ok(b.ToResponse()));

    [HttpGet("bookings/{id:guid}/payments/{paymentId:guid}/receipt")]
    [ProducesResponseType<DocumentDownloadResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Receipt(Guid id, Guid paymentId, [FromServices] IQueryHandler<GetMyReceiptQuery, Result<ReceiptLinkDto>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new GetMyReceiptQuery(id, paymentId), ct)).ToActionResult(this, l => Ok(new DocumentDownloadResponse(l.Url, l.ExpiresAt)));
}
