namespace Piston.Contracts.Rentals;

/// <summary>A car a customer can ask to rent.</summary>
public sealed record RentableCarResponse(
    Guid VehicleId,
    string Name,
    string Make,
    string Model,
    int Year,
    string? Variant,
    string? Colour,
    string FuelType,
    string Transmission,
    int OdometerKm,
    string? PhotoUrl,
    decimal DailyRate,
    decimal Deposit,
    int MinDays,
    string? Terms,
    string OwnerName,
    string? OwnerCity,
    string? OwnerPhone,
    IReadOnlyList<BlockedDaysResponse> Blocked);

public sealed record BlockedDaysResponse(DateOnly StartDate, DateOnly EndDate);

public sealed record RequestBookingRequest(Guid VehicleId, DateOnly StartDate, DateOnly EndDate);

/// <summary>Channel is Card, JazzCash or Easypaisa. Card and wallet details are only checked, never stored.</summary>
public sealed record PayRequest(
    PaymentMethod Method,
    decimal Amount,
    string? CardNumber = null,
    string? CardHolder = null,
    string? Expiry = null,
    string? Cvv = null,
    string? WalletNumber = null,
    string? WalletPin = null);

/// <summary>A booking as the customer sees it.</summary>
public sealed record MyBookingResponse(
    BookingResponse Booking,
    string? PhotoUrl,
    string OwnerName,
    string? OwnerPhone,
    decimal DepositDue,
    decimal AmountDueNow,
    bool CanPay,
    bool CanCancel);
