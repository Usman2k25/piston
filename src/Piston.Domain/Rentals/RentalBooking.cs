using Piston.Domain.Common;

namespace Piston.Domain.Rentals;

public enum BookingStatus
{
    Requested,
    Confirmed,
    CheckedOut,
    Returned,
    Closed,
    Cancelled,
}

/// <summary>
/// One rental of one car to one customer. The life cycle is a small state machine:
/// Requested → Confirmed → CheckedOut → Returned → Closed, and Requested/Confirmed → Cancelled.
/// Each step is a method that refuses to run from the wrong state.
/// Dates are half-open: a booking from 1st to 4th uses the car on the 1st, 2nd and 3rd and it is
/// back on the 4th, so another booking may start on the 4th.
/// </summary>
public sealed class RentalBooking : Entity
{
    private readonly List<RentalPayment> _payments = [];

    private RentalBooking()
    {
    }

    public RentalBooking(Guid vehicleId, Guid customerId, DateOnly startDate, DateOnly endDate, Money dailyRate, Money deposit)
    {
        if (endDate <= startDate)
        {
            throw new DomainException("invalid_dates", "The return date must be after the start date.");
        }

        if (dailyRate == Money.Zero)
        {
            throw new DomainException("must_be_positive", "Daily rate must be greater than zero.");
        }

        VehicleId = Guard.NotEmpty(vehicleId, "Vehicle");
        CustomerId = Guard.NotEmpty(customerId, "Customer");
        StartDate = startDate;
        EndDate = endDate;
        DailyRate = dailyRate;
        Deposit = deposit;
        ExtraCharges = Money.Zero;
        Status = BookingStatus.Requested;
        RecalculateTotal();
    }

    public Guid VehicleId { get; private set; }

    public Guid CustomerId { get; private set; }

    public DateOnly StartDate { get; private set; }

    public DateOnly EndDate { get; private set; }

    public Money DailyRate { get; private set; }

    public Money Deposit { get; private set; }

    public BookingStatus Status { get; private set; }

    public Kilometres? OdometerOut { get; private set; }

    public Kilometres? OdometerIn { get; private set; }

    /// <summary>Fuel gauge at check-out, 0–100 %.</summary>
    public int? FuelOut { get; private set; }

    public int? FuelIn { get; private set; }

    public string? ConditionOut { get; private set; }

    public string? ConditionIn { get; private set; }

    public Money ExtraCharges { get; private set; }

    /// <summary>Days × daily rate + extra charges (the deposit is held, not income).</summary>
    public Money TotalAmount { get; private set; }

    public IReadOnlyList<RentalPayment> Payments => _payments;

    public int Days => EndDate.DayNumber - StartDate.DayNumber;

    /// <summary>Confirmed and checked-out bookings hold the car; others do not block the calendar.</summary>
    public bool BlocksCalendar => Status is BookingStatus.Confirmed or BookingStatus.CheckedOut;

    /// <summary>Half-open overlap: [start, end) intersects [otherStart, otherEnd).</summary>
    public bool Overlaps(DateOnly otherStart, DateOnly otherEnd) => StartDate < otherEnd && otherStart < EndDate;

    /// <summary>True if any calendar-blocking booking (other than <paramref name="ignoreId"/>) overlaps the dates.</summary>
    public static bool ClashesWithAny(IEnumerable<RentalBooking> existing, DateOnly start, DateOnly end, Guid? ignoreId = null) =>
        existing.Any(b => b.Id != ignoreId && b.BlocksCalendar && b.Overlaps(start, end));

    public void Confirm(DateTimeOffset now)
    {
        Require(BookingStatus.Requested, "confirm");
        Status = BookingStatus.Confirmed;
        Touch(now);
    }

    public void CheckOut(Kilometres odometerOut, int fuelPercent, string? condition, DateTimeOffset now)
    {
        Require(BookingStatus.Confirmed, "check out");
        OdometerOut = odometerOut;
        FuelOut = CheckFuel(fuelPercent);
        ConditionOut = Guard.Optional(condition, "Condition notes", 2000);
        Status = BookingStatus.CheckedOut;
        Touch(now);
    }

    public void Return(Kilometres odometerIn, int fuelPercent, string? damageNotes, Money extraCharges, DateTimeOffset now)
    {
        Require(BookingStatus.CheckedOut, "return");
        if (OdometerOut is { } outKm && odometerIn < outKm)
        {
            throw new DomainException("odometer_lower_than_checkout", $"Return odometer cannot be lower than at check-out ({outKm}).");
        }

        OdometerIn = odometerIn;
        FuelIn = CheckFuel(fuelPercent);
        ConditionIn = Guard.Optional(damageNotes, "Damage notes", 2000);
        ExtraCharges = extraCharges;
        Status = BookingStatus.Returned;
        RecalculateTotal();
        Touch(now);
    }

    public void Close(DateTimeOffset now)
    {
        Require(BookingStatus.Returned, "close");
        Status = BookingStatus.Closed;
        Touch(now);
    }

    public void Cancel(DateTimeOffset now)
    {
        if (Status is not (BookingStatus.Requested or BookingStatus.Confirmed))
        {
            throw new DomainException("invalid_booking_state", $"A {Status} booking cannot be cancelled.");
        }

        Status = BookingStatus.Cancelled;
        Touch(now);
    }

    public RentalPayment AddPayment(DateOnly date, Money amount, PaymentMethod method, PaymentKind kind, string? reference, DateTimeOffset now)
    {
        if (Status == BookingStatus.Cancelled && kind != PaymentKind.Refund)
        {
            throw new DomainException("booking_cancelled", "Only refunds can be recorded on a cancelled booking.");
        }

        var payment = new RentalPayment(Id, date, amount, method, kind, reference);
        _payments.Add(payment);
        Touch(now);
        return payment;
    }

    private void RecalculateTotal() => TotalAmount = DailyRate * Days + ExtraCharges;

    private void Require(BookingStatus expected, string action)
    {
        if (Status != expected)
        {
            throw new DomainException("invalid_booking_state", $"Cannot {action} a booking that is {Status} (it must be {expected}).");
        }
    }

    private static int CheckFuel(int percent) =>
        percent is < 0 or > 100
            ? throw new DomainException("invalid_fuel_level", "Fuel level must be between 0 and 100 %.")
            : percent;
}
