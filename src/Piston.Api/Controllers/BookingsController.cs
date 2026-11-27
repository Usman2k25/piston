using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Piston.Api.Http;
using Piston.Application.Common;
using Piston.Application.Documents;
using Piston.Application.Rentals;
using Piston.Contracts.Documents;
using Piston.Contracts.Rentals;
using Piston.Domain.Users;

namespace Piston.Api.Controllers;

/// <summary>Renters the owner keeps on file. CNIC and phone are private: they never appear on a passport.</summary>
[ApiController]
[Route("api/customers")]
[Authorize(Roles = Roles.Owner)]
public sealed class CustomersController : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<CustomerResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromServices] IQueryHandler<ListCustomersQuery, Result<IReadOnlyList<CustomerDto>>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new ListCustomersQuery(), ct)).ToActionResult(this, l => Ok(l.Select(c => c.ToResponse()).ToList()));

    /// <summary>The customer with their bookings, total paid and balance due.</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<CustomerDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid id, [FromServices] IQueryHandler<GetCustomerQuery, Result<CustomerDetailDto>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new GetCustomerQuery(id), ct)).ToActionResult(this, c => Ok(c.ToResponse()));

    [HttpPost]
    [ProducesResponseType<CustomerResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create(CustomerRequest request, [FromServices] ICommandHandler<CreateCustomerCommand, Result<CustomerDto>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(request.ToCreateCommand(), ct)).ToActionResult(this, c => CreatedAtAction(nameof(Get), new { id = c.Id }, c.ToResponse()));

    [HttpPut("{id:guid}")]
    [ProducesResponseType<CustomerResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(Guid id, CustomerRequest request, [FromServices] ICommandHandler<UpdateCustomerCommand, Result<CustomerDto>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(request.ToUpdateCommand(id), ct)).ToActionResult(this, c => Ok(c.ToResponse()));

    /// <summary>409 when the customer has bookings (their rental history is kept).</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(Guid id, [FromServices] ICommandHandler<DeleteCustomerCommand, Result> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new DeleteCustomerCommand(id), ct)).ToActionResult(this);
}

/// <summary>
/// Bookings: Requested → Confirmed → CheckedOut → Returned → Closed (or Cancelled). Days already held by a
/// confirmed or checked-out booking are refused with 409. Wrong-state steps are 409 too.
/// </summary>
[ApiController]
[Authorize(Roles = Roles.Owner)]
public sealed class BookingsController : ControllerBase
{
    // ---- Per car: rental settings and availability ----

    /// <summary>The car's rental settings, or 204 when none have been set.</summary>
    [HttpGet("api/vehicles/{vehicleId:guid}/rental-settings")]
    [ProducesResponseType<RentalSettingsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> GetSettings(Guid vehicleId, [FromServices] IQueryHandler<GetRentalSettingsQuery, Result<RentalSettingsDto?>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new GetRentalSettingsQuery(vehicleId), ct)).ToActionResult(this, s => s is null ? NoContent() : Ok(s.ToResponse()));

    [HttpPut("api/vehicles/{vehicleId:guid}/rental-settings")]
    [ProducesResponseType<RentalSettingsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> SetSettings(
        Guid vehicleId, RentalSettingsRequest r, [FromServices] ICommandHandler<SetRentalSettingsCommand, Result<RentalSettingsDto>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new SetRentalSettingsCommand(vehicleId, r.DailyRate, r.Deposit, r.MinDays, r.Terms, r.IsActive), ct))
        .ToActionResult(this, s => Ok(s.ToResponse()));

    /// <summary>Periods in [from, to) held by confirmed or checked-out bookings.</summary>
    [HttpGet("api/vehicles/{vehicleId:guid}/availability")]
    [ProducesResponseType<AvailabilityResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Availability(
        Guid vehicleId, [FromQuery] DateOnly from, [FromQuery] DateOnly to,
        [FromServices] IQueryHandler<GetAvailabilityQuery, Result<AvailabilityDto>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new GetAvailabilityQuery(vehicleId, from, to), ct)).ToActionResult(this, a => Ok(a.ToResponse()));

    // ---- Bookings ----

    /// <summary>The owner's bookings, optionally for one car and/or touching [from, to).</summary>
    [HttpGet("api/bookings")]
    [ProducesResponseType<IReadOnlyList<BookingResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(
        [FromQuery] Guid? vehicleId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
        [FromServices] IQueryHandler<ListBookingsQuery, Result<IReadOnlyList<BookingDto>>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new ListBookingsQuery(vehicleId, from, to), ct)).ToActionResult(this, l => Ok(l.Select(b => b.ToResponse()).ToList()));

    [HttpGet("api/bookings/{id:guid}")]
    [ProducesResponseType<BookingResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid id, [FromServices] IQueryHandler<GetBookingQuery, Result<BookingDto>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new GetBookingQuery(id), ct)).ToActionResult(this, b => Ok(b.ToResponse()));

    /// <summary>A new Requested booking. 409 booking_overlap when the days are already held.</summary>
    [HttpPost("api/bookings")]
    [ProducesResponseType<BookingResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(CreateBookingRequest request, [FromServices] ICommandHandler<CreateBookingCommand, Result<BookingDto>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(request.ToCommand(), ct)).ToActionResult(this, b => CreatedAtAction(nameof(Get), new { id = b.Id }, b.ToResponse()));

    [HttpPost("api/bookings/{id:guid}/confirm")]
    [ProducesResponseType<BookingResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Confirm(Guid id, [FromServices] ICommandHandler<ConfirmBookingCommand, Result<BookingDto>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new ConfirmBookingCommand(id), ct)).ToActionResult(this, b => Ok(b.ToResponse()));

    /// <summary>Hand the car over; adds an odometer reading (RentalOut) and marks the car Rented.</summary>
    [HttpPost("api/bookings/{id:guid}/checkout")]
    [ProducesResponseType<BookingResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CheckOut(Guid id, CheckOutRequest r, [FromServices] ICommandHandler<CheckOutBookingCommand, Result<BookingDto>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new CheckOutBookingCommand(id, r.OdometerKm, r.FuelPercent, r.ConditionNotes), ct)).ToActionResult(this, b => Ok(b.ToResponse()));

    /// <summary>Take the car back; adds an odometer reading (RentalReturn) and any extra charges.</summary>
    [HttpPost("api/bookings/{id:guid}/return")]
    [ProducesResponseType<BookingResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Return(Guid id, ReturnRequest r, [FromServices] ICommandHandler<ReturnBookingCommand, Result<BookingDto>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new ReturnBookingCommand(id, r.OdometerKm, r.FuelPercent, r.DamageNotes, r.ExtraCharges), ct)).ToActionResult(this, b => Ok(b.ToResponse()));

    /// <summary>409 balance_due while the customer still owes money.</summary>
    [HttpPost("api/bookings/{id:guid}/close")]
    [ProducesResponseType<BookingResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Close(Guid id, [FromServices] ICommandHandler<CloseBookingCommand, Result<BookingDto>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new CloseBookingCommand(id), ct)).ToActionResult(this, b => Ok(b.ToResponse()));

    [HttpPost("api/bookings/{id:guid}/cancel")]
    [ProducesResponseType<BookingResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Cancel(Guid id, [FromServices] ICommandHandler<CancelBookingCommand, Result<BookingDto>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new CancelBookingCommand(id), ct)).ToActionResult(this, b => Ok(b.ToResponse()));

    /// <summary>Record money received (deposit, rent, extra) or paid back (refund). Returns the updated booking.</summary>
    [HttpPost("api/bookings/{id:guid}/payments")]
    [ProducesResponseType<BookingResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> AddPayment(Guid id, PaymentRequest r, [FromServices] ICommandHandler<AddPaymentCommand, Result<BookingDto>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(r.ToCommand(id), ct)).ToActionResult(this, b => Ok(b.ToResponse()));

    /// <summary>The rental agreement as a PDF download.</summary>
    [HttpGet("api/bookings/{id:guid}/agreement.pdf")]
    [Produces("application/pdf")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> AgreementPdf(Guid id, [FromServices] IQueryHandler<GetAgreementPdfQuery, Result<PdfFile>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new GetAgreementPdfQuery(id), ct)).ToActionResult(this, f => File(f.Content, "application/pdf", f.FileName));

    /// <summary>Generates the agreement and saves it among the booking's documents (open it with the documents download link).</summary>
    [HttpPost("api/bookings/{id:guid}/agreement")]
    [ProducesResponseType<DocumentResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> SaveAgreement(Guid id, [FromServices] ICommandHandler<SaveAgreementCommand, Result<DocumentDto>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new SaveAgreementCommand(id), ct)).ToActionResult(this, d => StatusCode(StatusCodes.Status201Created, d.ToResponse()));
}
