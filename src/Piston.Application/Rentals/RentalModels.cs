using Piston.Domain.Rentals;
using Piston.Domain.Vehicles;

namespace Piston.Application.Rentals;

// ---- Customers ----

public interface ICustomerFields
{
    string FullName { get; }

    string Phone { get; }

    string? Cnic { get; }

    string? LicenceNo { get; }

    string? Notes { get; }
}

public sealed record CreateCustomerCommand(string FullName, string Phone, string? Cnic, string? LicenceNo, string? Notes) : ICustomerFields;

public sealed record UpdateCustomerCommand(Guid CustomerId, string FullName, string Phone, string? Cnic, string? LicenceNo, string? Notes) : ICustomerFields;

public sealed record DeleteCustomerCommand(Guid CustomerId);

public sealed record ListCustomersQuery;

public sealed record GetCustomerQuery(Guid CustomerId);

public sealed record CustomerDto(Guid Id, string FullName, string Phone, string? Cnic, string? LicenceNo, string? Notes, DateTimeOffset CreatedAt)
{
    public static CustomerDto From(Customer c) => new(c.Id, c.FullName, c.Phone, c.Cnic, c.LicenceNo, c.Notes, c.CreatedAt);
}

/// <summary>A customer with their rental history.</summary>
public sealed record CustomerDetailDto(CustomerDto Customer, IReadOnlyList<BookingDto> Bookings, decimal TotalPaid, decimal BalanceDue);

// ---- Rental settings ----

public sealed record GetRentalSettingsQuery(Guid VehicleId);

public sealed record SetRentalSettingsCommand(Guid VehicleId, decimal DailyRate, decimal Deposit, int MinDays, string? Terms, bool IsActive);

public sealed record RentalSettingsDto(Guid VehicleId, decimal DailyRate, decimal Deposit, int MinDays, string? Terms, bool IsActive)
{
    public static RentalSettingsDto From(VehicleRentalSettings s) =>
        new(s.VehicleId, s.DailyRate.Amount, s.Deposit.Amount, s.MinDays, s.Terms, s.IsActive);
}

// ---- Bookings ----

/// <param name="DailyRate">Null = the car's rental settings.</param>
/// <param name="Deposit">Null = the car's rental settings (or none).</param>
public sealed record CreateBookingCommand(
    Guid VehicleId, Guid CustomerId, DateOnly StartDate, DateOnly EndDate, decimal? DailyRate, decimal? Deposit);

public sealed record ConfirmBookingCommand(Guid BookingId);

public sealed record CheckOutBookingCommand(Guid BookingId, int OdometerKm, int FuelPercent, string? ConditionNotes);

public sealed record ReturnBookingCommand(Guid BookingId, int OdometerKm, int FuelPercent, string? DamageNotes, decimal ExtraCharges);

public sealed record CloseBookingCommand(Guid BookingId);

public sealed record CancelBookingCommand(Guid BookingId);

public sealed record AddPaymentCommand(Guid BookingId, DateOnly Date, decimal Amount, PaymentMethod Method, PaymentKind Kind, string? Reference);

public sealed record GetBookingQuery(Guid BookingId);

/// <summary>All filters optional. With dates: bookings that touch [From, To).</summary>
public sealed record ListBookingsQuery(Guid? VehicleId = null, DateOnly? From = null, DateOnly? To = null);

/// <summary>Days a car is held by confirmed or checked-out bookings within [From, To).</summary>
public sealed record GetAvailabilityQuery(Guid VehicleId, DateOnly From, DateOnly To);

public sealed record GetAgreementPdfQuery(Guid BookingId);

/// <summary>Generates the agreement and keeps it with the booking's documents.</summary>
public sealed record SaveAgreementCommand(Guid BookingId);

public sealed record PaymentDto(Guid Id, DateOnly Date, decimal Amount, PaymentMethod Method, PaymentKind Kind, string? Reference)
{
    public static PaymentDto From(RentalPayment p) => new(p.Id, p.Date, p.Amount.Amount, p.Method, p.Kind, p.Reference);
}

public sealed record BookingDto(
    Guid Id,
    Guid VehicleId,
    string VehicleName,
    string? RegistrationNo,
    Guid CustomerId,
    string CustomerName,
    string CustomerPhone,
    DateOnly StartDate,
    DateOnly EndDate,
    int Days,
    decimal DailyRate,
    decimal Deposit,
    BookingStatus Status,
    int? OdometerOut,
    int? OdometerIn,
    int? FuelOut,
    int? FuelIn,
    string? ConditionOut,
    string? ConditionIn,
    decimal ExtraCharges,
    decimal TotalAmount,
    decimal Income,
    decimal DepositHeld,
    decimal BalanceDue,
    IReadOnlyList<PaymentDto> Payments,
    DateTimeOffset CreatedAt)
{
    public static BookingDto From(RentalBooking b, Vehicle? vehicle, Customer? customer)
    {
        var ledger = RentalLedger.For(b);
        return new BookingDto(
            b.Id,
            b.VehicleId,
            vehicle?.DisplayName ?? "Unknown car",
            vehicle?.RegistrationNo,
            b.CustomerId,
            customer?.FullName ?? "Unknown customer",
            customer?.Phone ?? string.Empty,
            b.StartDate,
            b.EndDate,
            b.Days,
            b.DailyRate.Amount,
            b.Deposit.Amount,
            b.Status,
            b.OdometerOut?.Value,
            b.OdometerIn?.Value,
            b.FuelOut,
            b.FuelIn,
            b.ConditionOut,
            b.ConditionIn,
            b.ExtraCharges.Amount,
            b.TotalAmount.Amount,
            ledger.Income,
            ledger.DepositHeld.Amount,
            ledger.BalanceDue,
            b.Payments.OrderBy(p => p.Date).ThenBy(p => p.CreatedAt).Select(PaymentDto.From).ToList(),
            b.CreatedAt);
    }
}

public sealed record BlockedPeriodDto(Guid BookingId, DateOnly StartDate, DateOnly EndDate, BookingStatus Status, string CustomerName);

public sealed record AvailabilityDto(Guid VehicleId, DateOnly From, DateOnly To, IReadOnlyList<BlockedPeriodDto> Blocked);

/// <summary>Everything the agreement PDF prints. Customer CNIC/licence appear here and nowhere public.</summary>
public sealed record RentalAgreementModel(
    BookingDto Booking,
    string OwnerName,
    string? OwnerCity,
    string? CustomerCnic,
    string? CustomerLicenceNo,
    string? Terms,
    DateTimeOffset GeneratedAt);

public sealed record PdfFile(string FileName, byte[] Content);
