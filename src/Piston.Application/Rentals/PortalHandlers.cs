using System.Globalization;
using FluentValidation;
using Piston.Application.Auth;
using Piston.Application.Common;
using Piston.Domain.Common;
using Piston.Domain.Rentals;
using Piston.Domain.Vehicles;

namespace Piston.Application.Rentals;

/// <summary>Shared by the customer-portal handlers: builds DTOs (photo, owner contact, what is due).</summary>
public sealed class PortalMapper(
    ICurrentUser currentUser,
    IPortalRepository portal,
    IRentalRepository rentals,
    IVehicleRepository vehicles,
    IAuthService accounts,
    IFileStorage storage)
{
    private static readonly TimeSpan PhotoLifetime = TimeSpan.FromHours(1);

    public async Task<RentableCarDto> ToCarAsync(RentableCar car, CancellationToken ct)
    {
        var map = await PhotosAsync([car.Vehicle], ct);
        var blocked = await rentals.ListBlockingBookingsAsync(car.Vehicle.Id, DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1), DateOnly.FromDateTime(DateTime.UtcNow).AddDays(400), ct);
        return await BuildCarAsync(car, map, blocked.Select(b => new BlockedDaysDto(b.StartDate, b.EndDate)).ToList(), ct);
    }

    public async Task<IReadOnlyList<RentableCarDto>> ToCarsAsync(IReadOnlyList<RentableCar> cars, CancellationToken ct)
    {
        var map = await PhotosAsync(cars.Select(c => c.Vehicle).ToList(), ct);
        var list = new List<RentableCarDto>();
        foreach (var car in cars)
        {
            list.Add(await BuildCarAsync(car, map, [], ct));
        }

        return list;
    }

    private async Task<RentableCarDto> BuildCarAsync(RentableCar car, IReadOnlyDictionary<string, string> photos, IReadOnlyList<BlockedDaysDto> blocked, CancellationToken ct)
    {
        var v = car.Vehicle;
        var owner = await accounts.GetProfileAsync(v.OwnerId, ct);
        return new RentableCarDto(
            v.Id, v.DisplayName, v.Make, v.Model, v.Year, v.Variant, v.Colour, v.FuelType.ToString(), v.Transmission.ToString(),
            v.CurrentOdometerKm.Value, v.PhotoKey is { } key && photos.TryGetValue(key, out var url) ? url : null,
            car.Settings.DailyRate.Amount, car.Settings.Deposit.Amount, car.Settings.MinDays, car.Settings.Terms,
            owner.IsSuccess ? owner.Value.DisplayName : "Owner", owner.IsSuccess ? owner.Value.City : null, owner.IsSuccess ? owner.Value.Phone : null,
            blocked);
    }

    public async Task<MyBookingDto> ToMyBookingAsync(RentalBooking booking, CancellationToken ct)
    {
        var vehicle = await vehicles.GetByIdAsync(booking.VehicleId, ct);
        var customer = await portal.GetCustomerAsync(booking.CustomerId, ct);
        var photos = vehicle is null ? new Dictionary<string, string>() : await PhotosAsync([vehicle], ct);
        var owner = vehicle is null ? null : await accounts.GetProfileAsync(vehicle.OwnerId, ct);
        return Build(booking, vehicle, customer, photos, owner is { IsSuccess: true } ? owner.Value : null);
    }

    public async Task<IReadOnlyList<MyBookingDto>> ToMyBookingsAsync(IReadOnlyList<RentalBooking> bookings, CancellationToken ct)
    {
        var list = new List<MyBookingDto>();
        foreach (var b in bookings)
        {
            list.Add(await ToMyBookingAsync(b, ct));
        }

        return list;
    }

    private static MyBookingDto Build(RentalBooking b, Vehicle? vehicle, Customer? customer, IReadOnlyDictionary<string, string> photos, UserProfile? owner)
    {
        var dto = BookingDto.From(b, vehicle, customer);
        var depositDue = DepositDue(b);
        var due = depositDue + Math.Max(0, dto.BalanceDue);
        var canPay = b.Status is BookingStatus.Confirmed or BookingStatus.CheckedOut or BookingStatus.Returned && due > 0;
        return new MyBookingDto(
            dto,
            vehicle?.PhotoKey is { } key && photos.TryGetValue(key, out var url) ? url : null,
            owner?.DisplayName ?? "Owner",
            owner?.Phone,
            depositDue,
            due,
            canPay,
            b.Status is BookingStatus.Requested or BookingStatus.Confirmed);
    }

    public static decimal DepositDue(RentalBooking b) =>
        b.Status == BookingStatus.Cancelled
            ? 0
            : Math.Max(0, b.Deposit.Amount - b.Payments.Where(p => p.Kind == PaymentKind.Deposit).Sum(p => p.Amount.Amount));

    private async Task<IReadOnlyDictionary<string, string>> PhotosAsync(IReadOnlyCollection<Vehicle> cars, CancellationToken ct)
    {
        var keys = cars.Where(v => v.PhotoKey is not null).Select(v => v.PhotoKey!).Distinct().ToList();
        return keys.Count == 0 ? new Dictionary<string, string>() : await storage.GetSignedUrlsAsync(keys, PhotoLifetime, ct);
    }

    public Guid UserId => currentUser.UserId;
}

public sealed class ListRentableCarsHandler(IPortalRepository portal, PortalMapper mapper)
    : IQueryHandler<ListRentableCarsQuery, Result<IReadOnlyList<RentableCarDto>>>
{
    public async Task<Result<IReadOnlyList<RentableCarDto>>> HandleAsync(ListRentableCarsQuery q, CancellationToken ct = default)
    {
        var cars = await portal.ListRentableAsync(ct);
        var dtos = await mapper.ToCarsAsync(cars, ct);
        IEnumerable<RentableCarDto> result = dtos;
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var s = q.Search.Trim();
            result = result.Where(c => c.Name.Contains(s, StringComparison.OrdinalIgnoreCase) || c.Make.Contains(s, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(q.City))
        {
            result = result.Where(c => string.Equals(c.OwnerCity, q.City, StringComparison.OrdinalIgnoreCase));
        }

        return result.OrderBy(c => c.DailyRate).ToList();
    }
}

public sealed class GetRentableCarHandler(IPortalRepository portal, PortalMapper mapper) : IQueryHandler<GetRentableCarQuery, Result<RentableCarDto>>
{
    public async Task<Result<RentableCarDto>> HandleAsync(GetRentableCarQuery q, CancellationToken ct = default) =>
        await portal.GetRentableAsync(q.VehicleId, ct) is { } car ? await mapper.ToCarAsync(car, ct) : Error.NotFound("Car");
}

public sealed class RequestBookingValidator : AbstractValidator<RequestBookingCommand>
{
    public RequestBookingValidator(IClock clock)
    {
        RuleFor(x => x.VehicleId).NotEmpty();
        RuleFor(x => x.StartDate).GreaterThanOrEqualTo(_ => clock.Today).WithMessage("The start date cannot be in the past.");
        RuleFor(x => x.StartDate).LessThanOrEqualTo(_ => clock.Today.AddDays(365)).WithMessage("Book at most a year ahead.");
        RuleFor(x => x.EndDate).GreaterThan(x => x.StartDate).WithMessage("The return date must be after the start date.");
        RuleFor(x => x).Must(x => x.EndDate.DayNumber - x.StartDate.DayNumber <= 60).WithName("EndDate").WithMessage("You can rent a car for at most 60 days.");
    }
}

/// <summary>
/// The customer asks to rent a car. The owner's customer record is made (or refreshed) from the customer's
/// own profile, so nobody types the customer in by hand. The booking starts as Requested; the owner confirms it.
/// </summary>
public sealed class RequestBookingHandler(
    IValidator<RequestBookingCommand> validator,
    ICurrentUser currentUser,
    IAuthService accounts,
    IPortalRepository portal,
    IRentalRepository rentals,
    PortalMapper mapper,
    INotificationPublisher notifications,
    IAuditLog audit,
    IUnitOfWork unitOfWork,
    IClock clock) : ICommandHandler<RequestBookingCommand, Result<MyBookingDto>>
{
    public async Task<Result<MyBookingDto>> HandleAsync(RequestBookingCommand c, CancellationToken ct = default)
    {
        if (await validator.ValidateToErrorAsync(c, ct) is { } error)
        {
            return error;
        }

        var car = await portal.GetRentableAsync(c.VehicleId, ct);
        if (car is null)
        {
            return Error.NotFound("Car");
        }

        var profile = await accounts.GetProfileAsync(currentUser.UserId, ct);
        if (!profile.IsSuccess)
        {
            return profile.Error!;
        }

        var me = profile.Value;
        if (string.IsNullOrWhiteSpace(me.Phone) || string.IsNullOrWhiteSpace(me.Cnic) || string.IsNullOrWhiteSpace(me.LicenceNo))
        {
            return Error.Validation("Add your phone, CNIC and driving licence in Settings before you rent a car.");
        }

        var days = c.EndDate.DayNumber - c.StartDate.DayNumber;
        if (days < car.Settings.MinDays)
        {
            return Error.Validation($"This car is rented for at least {car.Settings.MinDays} days.",
                new Dictionary<string, string[]> { ["EndDate"] = [$"Minimum rental is {car.Settings.MinDays} days."] });
        }

        if (await CreateBookingHandler.ClashAsync(rentals, car.Vehicle.Id, c.StartDate, c.EndDate, null, ct) is { } clash)
        {
            return clash;
        }

        var ownerId = car.Vehicle.OwnerId;
        var customer = await portal.GetCustomerForUserAsync(ownerId, me.Id, ct);
        if (customer is null)
        {
            customer = new Customer(ownerId, me.DisplayName, me.Phone, me.Cnic, me.LicenceNo, "Registered customer", me.Id);
            rentals.Add(customer);
        }
        else
        {
            customer.Update(me.DisplayName, me.Phone, me.Cnic, me.LicenceNo, customer.Notes, clock.UtcNow);
        }

        var booking = new RentalBooking(car.Vehicle.Id, customer.Id, c.StartDate, c.EndDate, car.Settings.DailyRate, car.Settings.Deposit);
        rentals.Add(booking);
        audit.Record(nameof(RentalBooking), booking.Id, "RequestedByCustomer", car.Vehicle.Id);
        await unitOfWork.SaveChangesAsync(ct);

        await notifications.BookingChangedAsync(ownerId, new BookingChange(booking.Id, car.Vehicle.Id, booking.Status), ct);
        await notifications.DashboardChangedAsync(ownerId, new DashboardChange(car.Vehicle.Id, "Booking:Requested"), ct);
        return await mapper.ToMyBookingAsync(booking, ct);
    }
}

public sealed class ListMyBookingsHandler(IPortalRepository portal, ICurrentUser currentUser, PortalMapper mapper)
    : IQueryHandler<ListMyBookingsQuery, Result<IReadOnlyList<MyBookingDto>>>
{
    public async Task<Result<IReadOnlyList<MyBookingDto>>> HandleAsync(ListMyBookingsQuery q, CancellationToken ct = default) =>
        Result<IReadOnlyList<MyBookingDto>>.Success(await mapper.ToMyBookingsAsync(await portal.ListBookingsForUserAsync(currentUser.UserId, ct), ct));
}

public sealed class GetMyBookingHandler(IPortalRepository portal, ICurrentUser currentUser, PortalMapper mapper)
    : IQueryHandler<GetMyBookingQuery, Result<MyBookingDto>>
{
    public async Task<Result<MyBookingDto>> HandleAsync(GetMyBookingQuery q, CancellationToken ct = default) =>
        await portal.GetBookingForUserAsync(q.BookingId, currentUser.UserId, ct) is { } b ? await mapper.ToMyBookingAsync(b, ct) : Error.NotFound("Booking");
}

public sealed class CancelMyBookingHandler(
    ICurrentUser currentUser,
    IPortalRepository portal,
    IVehicleRepository vehicles,
    PortalMapper mapper,
    INotificationPublisher notifications,
    IAuditLog audit,
    IUnitOfWork unitOfWork,
    IClock clock) : ICommandHandler<CancelMyBookingCommand, Result<MyBookingDto>>
{
    public async Task<Result<MyBookingDto>> HandleAsync(CancelMyBookingCommand c, CancellationToken ct = default)
    {
        var booking = await portal.GetBookingForUserAsync(c.BookingId, currentUser.UserId, ct);
        if (booking is null)
        {
            return Error.NotFound("Booking");
        }

        var ledger = RentalLedger.For(booking);
        var lastMethod = booking.Payments.OrderByDescending(p => p.CreatedAt).Select(p => p.Method).FirstOrDefault();
        booking.Cancel(clock.UtcNow);

        // Everything the customer paid goes back (mock refund to the same channel).
        var paid = ledger.DepositsReceived.Amount + ledger.RentReceived.Amount + ledger.ExtrasReceived.Amount - ledger.Refunded.Amount;
        if (paid > 0)
        {
            booking.AddPayment(clock.Today, Money.Of(paid), lastMethod, PaymentKind.Refund, "REFUND-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant(), clock.UtcNow);
        }

        audit.Record(nameof(RentalBooking), booking.Id, "CancelledByCustomer", booking.VehicleId);
        await unitOfWork.SaveChangesAsync(ct);

        var vehicle = await vehicles.GetByIdAsync(booking.VehicleId, ct);
        if (vehicle is not null)
        {
            await notifications.BookingChangedAsync(vehicle.OwnerId, new BookingChange(booking.Id, vehicle.Id, booking.Status), ct);
            await notifications.DashboardChangedAsync(vehicle.OwnerId, new DashboardChange(vehicle.Id, "Booking:Cancelled"), ct);
        }

        return await mapper.ToMyBookingAsync(booking, ct);
    }
}

public sealed class PayBookingValidator : AbstractValidator<PayBookingCommand>
{
    public PayBookingValidator(IClock clock)
    {
        RuleFor(x => x.Amount).GreaterThan(0).LessThanOrEqualTo(10_000_000);
        RuleFor(x => x.Method).Must(m => m is PaymentMethod.Card or PaymentMethod.JazzCash or PaymentMethod.Easypaisa)
            .WithMessage("Pay by card, JazzCash or Easypaisa.");

        When(x => x.Method == PaymentMethod.Card, () =>
        {
            RuleFor(x => x.CardNumber).NotEmpty().Must(n => IsValidCard(n)).WithMessage("Enter a valid card number.");
            RuleFor(x => x.CardHolder).NotEmpty().MaximumLength(60).Must(h => PkFormats.IsPersonName(h)).WithMessage("Enter the name on the card.");
            RuleFor(x => x.Expiry).NotEmpty().Must(e => ExpiryOk(e, clock.Today)).WithMessage("Enter a valid expiry (MM/YY) that has not passed.");
            RuleFor(x => x.Cvv).NotEmpty().Matches(@"^\d{3,4}$").WithMessage("CVV is 3 or 4 digits.");
        });

        When(x => x.Method is PaymentMethod.JazzCash or PaymentMethod.Easypaisa, () =>
        {
            RuleFor(x => x.WalletNumber!).PkPhone();
            RuleFor(x => x.WalletPin).NotEmpty().Matches(@"^\d{4,5}$").WithMessage("Enter your 4 or 5 digit wallet PIN.");
        });
    }

    public static string Digits(string? s) => new((s ?? string.Empty).Where(char.IsAsciiDigit).ToArray());

    public static bool IsValidCard(string? number)
    {
        var d = Digits(number);
        if (d.Length is < 13 or > 19)
        {
            return false;
        }

        var sum = 0;
        for (var i = 0; i < d.Length; i++)
        {
            var n = d[d.Length - 1 - i] - '0';
            if (i % 2 == 1)
            {
                n *= 2;
                if (n > 9)
                {
                    n -= 9;
                }
            }

            sum += n;
        }

        return sum % 10 == 0;
    }

    public static bool ExpiryOk(string? text, DateOnly today)
    {
        var parts = (text ?? string.Empty).Split('/');
        if (parts.Length != 2 || !int.TryParse(parts[0], out var month) || !int.TryParse(parts[1], out var year) || month is < 1 or > 12)
        {
            return false;
        }

        year += year < 100 ? 2000 : 0;
        return new DateOnly(year, month, 1).AddMonths(1) > today;
    }
}

/// <summary>
/// Pays part or all of what is due through the (mock) gateway. The deposit is paid first; the rest is rent, then
/// extra charges. One receipt exists per saved payment line.
/// </summary>
public sealed class PayBookingHandler(
    IValidator<PayBookingCommand> validator,
    ICurrentUser currentUser,
    IPortalRepository portal,
    IVehicleRepository vehicles,
    IPaymentGateway gateway,
    PortalMapper mapper,
    INotificationPublisher notifications,
    IAuditLog audit,
    IUnitOfWork unitOfWork,
    IClock clock) : ICommandHandler<PayBookingCommand, Result<MyBookingDto>>
{
    public async Task<Result<MyBookingDto>> HandleAsync(PayBookingCommand c, CancellationToken ct = default)
    {
        if (await validator.ValidateToErrorAsync(c, ct) is { } error)
        {
            return error;
        }

        var booking = await portal.GetBookingForUserAsync(c.BookingId, currentUser.UserId, ct);
        if (booking is null)
        {
            return Error.NotFound("Booking");
        }

        if (booking.Status is not (BookingStatus.Confirmed or BookingStatus.CheckedOut or BookingStatus.Returned))
        {
            return Error.Conflict("not_payable", booking.Status == BookingStatus.Requested
                ? "The owner has not confirmed this request yet. You can pay once it is confirmed."
                : $"A {booking.Status} booking cannot be paid.");
        }

        var ledger = RentalLedger.For(booking);
        var depositDue = PortalMapper.DepositDue(booking);
        var balance = Math.Max(0, ledger.BalanceDue);
        var due = depositDue + balance;
        if (c.Amount > due)
        {
            return Error.Validation($"You only owe Rs {due:N0}.", new Dictionary<string, string[]> { ["Amount"] = [$"The most you can pay now is Rs {due:N0}."] });
        }

        var last4 = c.Method == PaymentMethod.Card ? PayBookingValidator.Digits(c.CardNumber)[^4..] : null;
        var wallet = c.Method == PaymentMethod.Card ? null : PkFormats.NormalisePhone(c.WalletNumber);
        var result = await gateway.ChargeAsync(new GatewayCharge(c.Method, c.Amount, currentUser.UserId.ToString(), last4, wallet), ct);
        if (!result.Approved)
        {
            return Error.Conflict("payment_declined", result.Message ?? "The payment was declined.");
        }

        // Deposit first, then rent, then extras.
        var remaining = c.Amount;
        var today = clock.Today;
        var depositPart = Math.Min(remaining, depositDue);
        remaining -= depositPart;
        var rentBaseDue = Math.Max(0, booking.DailyRate.Amount * booking.Days - ledger.RentReceived.Amount);
        var rentPart = Math.Min(remaining, rentBaseDue);
        remaining -= rentPart;
        var extraPart = remaining;

        void Add(decimal amount, PaymentKind kind)
        {
            if (amount > 0)
            {
                booking.AddPayment(today, Money.Of(amount), c.Method, kind, result.Reference, clock.UtcNow);
            }
        }

        Add(depositPart, PaymentKind.Deposit);
        Add(rentPart, PaymentKind.Rent);
        Add(extraPart, PaymentKind.Extra);
        audit.Record(nameof(RentalBooking), booking.Id, "PaidOnline", booking.VehicleId);
        await unitOfWork.SaveChangesAsync(ct);

        var vehicle = await vehicles.GetByIdAsync(booking.VehicleId, ct);
        if (vehicle is not null)
        {
            await notifications.BookingChangedAsync(vehicle.OwnerId, new BookingChange(booking.Id, vehicle.Id, booking.Status), ct);
            await notifications.DashboardChangedAsync(vehicle.OwnerId, new DashboardChange(vehicle.Id, "Payment"), ct);
        }

        return await mapper.ToMyBookingAsync(booking, ct);
    }
}

public sealed class GetMyReceiptHandler(
    ICurrentUser currentUser,
    IPortalRepository portal,
    IVehicleRepository vehicles,
    IAuthService accounts,
    IPdfGenerator pdf,
    IFileStorage storage,
    IClock clock) : IQueryHandler<GetMyReceiptQuery, Result<ReceiptLinkDto>>
{
    public async Task<Result<ReceiptLinkDto>> HandleAsync(GetMyReceiptQuery q, CancellationToken ct = default)
    {
        var booking = await portal.GetBookingForUserAsync(q.BookingId, currentUser.UserId, ct);
        var payment = booking?.Payments.FirstOrDefault(p => p.Id == q.PaymentId);
        if (booking is null || payment is null)
        {
            return Error.NotFound("Receipt");
        }

        var vehicle = await vehicles.GetByIdAsync(booking.VehicleId, ct);
        var customer = await portal.GetCustomerAsync(booking.CustomerId, ct);
        var owner = vehicle is null ? null : await accounts.GetProfileAsync(vehicle.OwnerId, ct);
        var ledger = RentalLedger.For(booking);
        var model = new ReceiptModel(
            "RCT-" + payment.Id.ToString("N")[^8..].ToUpperInvariant(),
            payment.Date,
            customer?.FullName ?? "Customer",
            customer?.Phone ?? string.Empty,
            vehicle?.DisplayName ?? "Car",
            vehicle?.RegistrationNo,
            booking.Id.ToString("N")[..8].ToUpperInvariant(),
            payment.Kind.ToString(),
            payment.Method.ToString(),
            payment.Reference,
            payment.Amount.Amount,
            Math.Max(0, ledger.BalanceDue),
            owner is { IsSuccess: true } ? owner.Value.DisplayName : "Owner",
            owner is { IsSuccess: true } ? owner.Value.City : null,
            clock.UtcNow);
        var key = $"receipts/{currentUser.UserId}/{payment.Id:N}-{Guid.NewGuid():N}.pdf";
        await using (var stream = new MemoryStream(pdf.Receipt(model)))
        {
            await storage.UploadAsync(key, stream, "application/pdf", ct);
        }

        var lifetime = TimeSpan.FromMinutes(10);
        return new ReceiptLinkDto(await storage.GetSignedUrlAsync(key, lifetime, ct), clock.UtcNow.Add(lifetime));
    }
}
