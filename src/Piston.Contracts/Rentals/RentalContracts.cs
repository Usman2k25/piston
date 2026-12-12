namespace Piston.Contracts.Rentals;

// Copies of the Domain enums (same names; they travel as text).

public enum BookingStatus
{
    Requested,
    Confirmed,
    CheckedOut,
    Returned,
    Closed,
    Cancelled,
}

public enum PaymentMethod
{
    Cash,
    BankTransfer,
    Other,
    Card,
    JazzCash,
    Easypaisa,
}

/// <summary>Deposits are held money; refunds come out of the deposit first; rent and extras are income.</summary>
public enum PaymentKind
{
    Deposit,
    Rent,
    Extra,
    Refund,
}

// ---- Customers ----

public sealed record CustomerRequest(string FullName, string Phone, string? Cnic = null, string? LicenceNo = null, string? Notes = null);

public sealed record CustomerResponse(Guid Id, string FullName, string Phone, string? Cnic, string? LicenceNo, string? Notes, DateTimeOffset CreatedAt);

public sealed record CustomerDetailResponse(CustomerResponse Customer, IReadOnlyList<BookingResponse> Bookings, decimal TotalPaid, decimal BalanceDue);

// ---- Rental settings ----

public sealed record RentalSettingsRequest(decimal DailyRate, decimal Deposit, int MinDays, string? Terms = null, bool IsActive = true);

public sealed record RentalSettingsResponse(Guid VehicleId, decimal DailyRate, decimal Deposit, int MinDays, string? Terms, bool IsActive);

// ---- Bookings ----

/// <summary>EndDate is the return day (not rented that day). Rate/deposit default to the car's rental settings.</summary>
public sealed record CreateBookingRequest(
    Guid VehicleId, Guid CustomerId, DateOnly StartDate, DateOnly EndDate, decimal? DailyRate = null, decimal? Deposit = null);

public sealed record CheckOutRequest(int OdometerKm, int FuelPercent, string? ConditionNotes = null);

public sealed record ReturnRequest(int OdometerKm, int FuelPercent, string? DamageNotes = null, decimal ExtraCharges = 0);

public sealed record PaymentRequest(DateOnly Date, decimal Amount, PaymentMethod Method, PaymentKind Kind, string? Reference = null);

public sealed record PaymentResponse(Guid Id, DateOnly Date, decimal Amount, PaymentMethod Method, PaymentKind Kind, string? Reference);

public sealed record BookingResponse(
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
    IReadOnlyList<PaymentResponse> Payments,
    DateTimeOffset CreatedAt);

public sealed record BlockedPeriodResponse(Guid BookingId, DateOnly StartDate, DateOnly EndDate, BookingStatus Status, string CustomerName);

public sealed record AvailabilityResponse(Guid VehicleId, DateOnly From, DateOnly To, IReadOnlyList<BlockedPeriodResponse> Blocked);
