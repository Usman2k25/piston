using FluentValidation;
using Piston.Application.Common;
using Piston.Application.Records;
using Piston.Domain.Common;
using Piston.Domain.Records;
using Piston.Domain.Rentals;
using Piston.Domain.Vehicles;

namespace Piston.Application.Rentals;

/// <summary>
/// Loads a booking only through its car's owner (someone else's booking = not found) and turns it
/// into a DTO with car and customer names. Shared by every booking handler.
/// </summary>
public sealed class BookingLoader(ICurrentUser currentUser, IRentalRepository rentals, IVehicleRepository vehicles, INotificationPublisher notifications)
{
    public async Task<(RentalBooking Booking, Vehicle Vehicle)?> LoadAsync(Guid bookingId, CancellationToken ct)
    {
        var owner = currentUser.UserId;
        var booking = await rentals.GetBookingForOwnerAsync(bookingId, owner, ct);
        var vehicle = booking is null ? null : await vehicles.GetForOwnerAsync(booking.VehicleId, owner, ct);
        return booking is null || vehicle is null ? null : (booking, vehicle);
    }

    public async Task<BookingDto> ToDtoAsync(RentalBooking booking, Vehicle vehicle, CancellationToken ct)
    {
        var customer = await rentals.GetCustomerForOwnerAsync(booking.CustomerId, currentUser.UserId, ct);
        return BookingDto.From(booking, vehicle, customer);
    }

    /// <summary>After a booking was saved: push BookingChanged (calendar) and DashboardChanged (income), then map it.</summary>
    public async Task<BookingDto> ChangedAsync(RentalBooking booking, Vehicle vehicle, CancellationToken ct)
    {
        await notifications.BookingChangedAsync(vehicle.OwnerId, new BookingChange(booking.Id, vehicle.Id, booking.Status), ct);
        await notifications.DashboardChangedAsync(vehicle.OwnerId, new DashboardChange(vehicle.Id, "Booking:" + booking.Status), ct);
        return await ToDtoAsync(booking, vehicle, ct);
    }
}

public sealed class CreateBookingValidator : AbstractValidator<CreateBookingCommand>
{
    public const int MaxDays = 365;

    public CreateBookingValidator()
    {
        RuleFor(x => x.VehicleId).NotEmpty();
        RuleFor(x => x.CustomerId).NotEmpty().WithMessage("Choose a customer.");
        RuleFor(x => x.EndDate).GreaterThan(x => x.StartDate).WithMessage("The return date must be after the start date.");
        RuleFor(x => x).Must(x => x.EndDate.DayNumber - x.StartDate.DayNumber <= MaxDays)
            .WithName("EndDate").WithMessage($"A booking can be at most {MaxDays} days.");
        RuleFor(x => x.DailyRate).GreaterThan(0).When(x => x.DailyRate is not null);
        RuleFor(x => x.Deposit).GreaterThanOrEqualTo(0).When(x => x.Deposit is not null);
    }
}

/// <summary>
/// A new booking starts as Requested. Rate and deposit default to the car's rental settings, the
/// minimum days rule comes from them too, and dates already held by a confirmed or checked-out
/// booking are refused straight away (409).
/// </summary>
public sealed class CreateBookingHandler(
    IValidator<CreateBookingCommand> validator,
    ICurrentUser currentUser,
    IVehicleRepository vehicles,
    IRentalRepository rentals,
    BookingLoader loader,
    IAuditLog audit,
    IUnitOfWork unitOfWork) : ICommandHandler<CreateBookingCommand, Result<BookingDto>>
{
    public async Task<Result<BookingDto>> HandleAsync(CreateBookingCommand c, CancellationToken cancellationToken = default)
    {
        if (await validator.ValidateToErrorAsync(c, cancellationToken) is { } error)
        {
            return error;
        }

        var owner = currentUser.UserId;
        var vehicle = await vehicles.GetForOwnerAsync(c.VehicleId, owner, cancellationToken);
        if (vehicle is null)
        {
            return Error.NotFound("Vehicle");
        }

        if (await rentals.GetCustomerForOwnerAsync(c.CustomerId, owner, cancellationToken) is null)
        {
            return Error.NotFound("Customer");
        }

        vehicle.EnsureEditable();
        var settings = await rentals.GetSettingsAsync(vehicle.Id, cancellationToken);
        var rate = c.DailyRate ?? settings?.DailyRate.Amount;
        if (rate is null)
        {
            return Error.Validation("Give a daily rate or set the car's rental settings first.",
                new Dictionary<string, string[]> { ["DailyRate"] = ["Daily rate is required."] });
        }

        var days = c.EndDate.DayNumber - c.StartDate.DayNumber;
        if (settings is not null && days < settings.MinDays)
        {
            return Error.Validation($"This car is rented for at least {settings.MinDays} days.",
                new Dictionary<string, string[]> { ["EndDate"] = [$"Minimum rental is {settings.MinDays} days."] });
        }

        if (await ClashAsync(rentals, vehicle.Id, c.StartDate, c.EndDate, null, cancellationToken) is { } clash)
        {
            return clash;
        }

        var booking = new RentalBooking(vehicle.Id, c.CustomerId, c.StartDate, c.EndDate,
            Money.Of(rate.Value), Money.Of(c.Deposit ?? settings?.Deposit.Amount ?? 0));
        rentals.Add(booking);
        audit.Record(nameof(RentalBooking), booking.Id, "Requested", vehicle.Id);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await loader.ChangedAsync(booking, vehicle, cancellationToken);
    }

    /// <summary>The overlap rule (half-open dates) against bookings that hold the car.</summary>
    internal static async Task<Error?> ClashAsync(IRentalRepository rentals, Guid vehicleId, DateOnly start, DateOnly end, Guid? ignore, CancellationToken ct)
    {
        var blocking = await rentals.ListBlockingBookingsAsync(vehicleId, start, end, ct);
        return RentalBooking.ClashesWithAny(blocking, start, end, ignore)
            ? Error.Conflict("booking_overlap", "The car is already booked for some of these days.")
            : null;
    }
}

/// <summary>Confirming is when the car is really held, so the overlap rule is checked again here.</summary>
public sealed class ConfirmBookingHandler(BookingLoader loader, IRentalRepository rentals, IAuditLog audit, IUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<ConfirmBookingCommand, Result<BookingDto>>
{
    public async Task<Result<BookingDto>> HandleAsync(ConfirmBookingCommand c, CancellationToken cancellationToken = default)
    {
        if (await loader.LoadAsync(c.BookingId, cancellationToken) is not { } loaded)
        {
            return Error.NotFound("Booking");
        }

        var (booking, vehicle) = loaded;

        vehicle.EnsureEditable();
        if (await CreateBookingHandler.ClashAsync(rentals, booking.VehicleId, booking.StartDate, booking.EndDate, booking.Id, cancellationToken) is { } clash)
        {
            return clash;
        }

        booking.Confirm(clock.UtcNow);
        audit.Record(nameof(RentalBooking), booking.Id, "Confirmed", vehicle.Id);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await loader.ChangedAsync(booking, vehicle, cancellationToken);
    }
}

public sealed class CheckOutBookingValidator : AbstractValidator<CheckOutBookingCommand>
{
    public CheckOutBookingValidator()
    {
        RuleFor(x => x.OdometerKm).InclusiveBetween(0, Kilometres.Max);
        RuleFor(x => x.FuelPercent).InclusiveBetween(0, 100);
        RuleFor(x => x.ConditionNotes).MaximumLength(2000);
    }
}

/// <summary>
/// Hands the car over: the booking records odometer/fuel/condition, an odometer reading
/// (source RentalOut) goes into the car's history, and the car becomes Rented.
/// </summary>
public sealed class CheckOutBookingHandler(IValidator<CheckOutBookingCommand> validator, BookingLoader loader, VehicleRecordWriter writer)
    : ICommandHandler<CheckOutBookingCommand, Result<BookingDto>>
{
    public async Task<Result<BookingDto>> HandleAsync(CheckOutBookingCommand c, CancellationToken cancellationToken = default)
    {
        if (await validator.ValidateToErrorAsync(c, cancellationToken) is { } error)
        {
            return error;
        }

        if (await loader.LoadAsync(c.BookingId, cancellationToken) is not { } loaded)
        {
            return Error.NotFound("Booking");
        }

        var (booking, vehicle) = loaded;

        vehicle.EnsureEditable();
        if (vehicle.Status == VehicleStatus.Rented)
        {
            return Error.Conflict("vehicle_rented", "The car is already out on another booking.");
        }

        booking.CheckOut(Kilometres.Of(c.OdometerKm), c.FuelPercent, c.ConditionNotes, writer.Now);
        await writer.RecordOdometerAsync(vehicle, c.OdometerKm, null, OdometerSource.RentalOut, cancellationToken);
        vehicle.MarkRentedOut(writer.Now);
        await writer.SaveAsync(vehicle, nameof(RentalBooking), booking.Id, "CheckedOut", cancellationToken);
        return await loader.ChangedAsync(booking, vehicle, cancellationToken);
    }
}

public sealed class ReturnBookingValidator : AbstractValidator<ReturnBookingCommand>
{
    public ReturnBookingValidator()
    {
        RuleFor(x => x.OdometerKm).InclusiveBetween(0, Kilometres.Max);
        RuleFor(x => x.FuelPercent).InclusiveBetween(0, 100);
        RuleFor(x => x.DamageNotes).MaximumLength(2000);
        RuleFor(x => x.ExtraCharges).GreaterThanOrEqualTo(0);
    }
}

/// <summary>Takes the car back: reading (RentalReturn), damage notes, extra charges; the car is available again.</summary>
public sealed class ReturnBookingHandler(IValidator<ReturnBookingCommand> validator, BookingLoader loader, VehicleRecordWriter writer)
    : ICommandHandler<ReturnBookingCommand, Result<BookingDto>>
{
    public async Task<Result<BookingDto>> HandleAsync(ReturnBookingCommand c, CancellationToken cancellationToken = default)
    {
        if (await validator.ValidateToErrorAsync(c, cancellationToken) is { } error)
        {
            return error;
        }

        if (await loader.LoadAsync(c.BookingId, cancellationToken) is not { } loaded)
        {
            return Error.NotFound("Booking");
        }

        var (booking, vehicle) = loaded;

        vehicle.EnsureEditable();
        booking.Return(Kilometres.Of(c.OdometerKm), c.FuelPercent, c.DamageNotes, Money.Of(c.ExtraCharges), writer.Now);
        await writer.RecordOdometerAsync(vehicle, c.OdometerKm, null, OdometerSource.RentalReturn, cancellationToken);
        vehicle.MarkReturnedFromRent(writer.Now);
        await writer.SaveAsync(vehicle, nameof(RentalBooking), booking.Id, "Returned", cancellationToken);
        return await loader.ChangedAsync(booking, vehicle, cancellationToken);
    }
}

/// <summary>Closing means "settled": refused while the customer still owes money.</summary>
public sealed class CloseBookingHandler(BookingLoader loader, IAuditLog audit, IUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<CloseBookingCommand, Result<BookingDto>>
{
    public async Task<Result<BookingDto>> HandleAsync(CloseBookingCommand c, CancellationToken cancellationToken = default)
    {
        if (await loader.LoadAsync(c.BookingId, cancellationToken) is not { } loaded)
        {
            return Error.NotFound("Booking");
        }

        var (booking, vehicle) = loaded;

        if (booking.Status == BookingStatus.Returned && RentalLedger.For(booking).BalanceDue > 0)
        {
            return Error.Conflict("balance_due", "The customer still owes money. Record the payment first.");
        }

        booking.Close(clock.UtcNow);
        audit.Record(nameof(RentalBooking), booking.Id, "Closed", vehicle.Id);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await loader.ChangedAsync(booking, vehicle, cancellationToken);
    }
}

public sealed class CancelBookingHandler(BookingLoader loader, IAuditLog audit, IUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<CancelBookingCommand, Result<BookingDto>>
{
    public async Task<Result<BookingDto>> HandleAsync(CancelBookingCommand c, CancellationToken cancellationToken = default)
    {
        if (await loader.LoadAsync(c.BookingId, cancellationToken) is not { } loaded)
        {
            return Error.NotFound("Booking");
        }

        var (booking, vehicle) = loaded;

        booking.Cancel(clock.UtcNow);
        audit.Record(nameof(RentalBooking), booking.Id, "Cancelled", vehicle.Id);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await loader.ChangedAsync(booking, vehicle, cancellationToken);
    }
}

public sealed class AddPaymentValidator : AbstractValidator<AddPaymentCommand>
{
    public AddPaymentValidator(IClock clock)
    {
        RuleFor(x => x.Amount).GreaterThan(0);
        RuleFor(x => x.Date).LessThanOrEqualTo(clock.Today).WithMessage("Payment date cannot be in the future.");
        RuleFor(x => x.Method).IsInEnum();
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.Reference).MaximumLength(100);
    }
}

/// <summary>Money received or refunded by hand (cash, bank transfer). There are no online payments.</summary>
public sealed class AddPaymentHandler(
    IValidator<AddPaymentCommand> validator,
    BookingLoader loader,
    IAuditLog audit,
    IUnitOfWork unitOfWork,
    IClock clock) : ICommandHandler<AddPaymentCommand, Result<BookingDto>>
{
    public async Task<Result<BookingDto>> HandleAsync(AddPaymentCommand c, CancellationToken cancellationToken = default)
    {
        if (await validator.ValidateToErrorAsync(c, cancellationToken) is { } error)
        {
            return error;
        }

        if (await loader.LoadAsync(c.BookingId, cancellationToken) is not { } loaded)
        {
            return Error.NotFound("Booking");
        }

        var (booking, vehicle) = loaded;

        vehicle.EnsureEditable(); // profit of a sold car is frozen
        var payment = booking.AddPayment(c.Date, Money.Of(c.Amount), c.Method, c.Kind, c.Reference, clock.UtcNow);
        audit.Record(nameof(RentalPayment), payment.Id, $"Recorded:{c.Kind}", vehicle.Id);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await loader.ChangedAsync(booking, vehicle, cancellationToken);
    }
}

public sealed class GetBookingHandler(BookingLoader loader) : IQueryHandler<GetBookingQuery, Result<BookingDto>>
{
    public async Task<Result<BookingDto>> HandleAsync(GetBookingQuery q, CancellationToken cancellationToken = default) =>
        await loader.LoadAsync(q.BookingId, cancellationToken) is { } loaded
            ? await loader.ToDtoAsync(loaded.Booking, loaded.Vehicle, cancellationToken)
            : Error.NotFound("Booking");
}

public sealed class ListBookingsHandler(ICurrentUser currentUser, IRentalRepository rentals, IVehicleRepository vehicles)
    : IQueryHandler<ListBookingsQuery, Result<IReadOnlyList<BookingDto>>>
{
    public async Task<Result<IReadOnlyList<BookingDto>>> HandleAsync(ListBookingsQuery q, CancellationToken cancellationToken = default)
    {
        var owner = currentUser.UserId;
        var cars = (await vehicles.ListForOwnerAsync(owner, cancellationToken)).ToDictionary(v => v.Id);
        if (q.VehicleId is { } id && !cars.ContainsKey(id))
        {
            return Error.NotFound("Vehicle");
        }

        var customers = (await rentals.ListCustomersAsync(owner, cancellationToken)).ToDictionary(c => c.Id);
        var bookings = await rentals.ListBookingsForOwnerAsync(owner, q.VehicleId, null, q.From, q.To, cancellationToken);
        return Result<IReadOnlyList<BookingDto>>.Success(bookings
            .Select(b => BookingDto.From(b, cars.GetValueOrDefault(b.VehicleId), customers.GetValueOrDefault(b.CustomerId)))
            .ToList());
    }
}

public sealed class GetAvailabilityHandler(ICurrentUser currentUser, IVehicleRepository vehicles, IRentalRepository rentals)
    : IQueryHandler<GetAvailabilityQuery, Result<AvailabilityDto>>
{
    public async Task<Result<AvailabilityDto>> HandleAsync(GetAvailabilityQuery q, CancellationToken cancellationToken = default)
    {
        if (q.To <= q.From || q.To.DayNumber - q.From.DayNumber > 400)
        {
            return Error.Validation("Choose a range of up to 400 days.");
        }

        var owner = currentUser.UserId;
        if (await vehicles.GetForOwnerAsync(q.VehicleId, owner, cancellationToken) is null)
        {
            return Error.NotFound("Vehicle");
        }

        var customers = (await rentals.ListCustomersAsync(owner, cancellationToken)).ToDictionary(c => c.Id);
        var blocked = (await rentals.ListBlockingBookingsAsync(q.VehicleId, q.From, q.To, cancellationToken))
            .Select(b => new BlockedPeriodDto(b.Id, b.StartDate, b.EndDate, b.Status, customers.GetValueOrDefault(b.CustomerId)?.FullName ?? "Customer"))
            .ToList();
        return new AvailabilityDto(q.VehicleId, q.From, q.To, blocked);
    }
}
