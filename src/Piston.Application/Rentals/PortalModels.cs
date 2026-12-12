using Piston.Domain.Rentals;
using Piston.Domain.Vehicles;

namespace Piston.Application.Rentals;

public sealed record RentableCar(Vehicle Vehicle, VehicleRentalSettings Settings);

public sealed record BlockedDaysDto(DateOnly StartDate, DateOnly EndDate);

public sealed record RentableCarDto(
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
    IReadOnlyList<BlockedDaysDto> Blocked);

public sealed record ListRentableCarsQuery(string? Search = null, string? City = null);

public sealed record GetRentableCarQuery(Guid VehicleId);

public sealed record RequestBookingCommand(Guid VehicleId, DateOnly StartDate, DateOnly EndDate);

public sealed record PayBookingCommand(
    Guid BookingId,
    PaymentMethod Method,
    decimal Amount,
    string? CardNumber,
    string? CardHolder,
    string? Expiry,
    string? Cvv,
    string? WalletNumber,
    string? WalletPin);

public sealed record CancelMyBookingCommand(Guid BookingId);

public sealed record ListMyBookingsQuery;

public sealed record GetMyBookingQuery(Guid BookingId);

public sealed record GetMyReceiptQuery(Guid BookingId, Guid PaymentId);

public sealed record MyBookingDto(
    BookingDto Booking,
    string? PhotoUrl,
    string OwnerName,
    string? OwnerPhone,
    decimal DepositDue,
    decimal AmountDueNow,
    bool CanPay,
    bool CanCancel);

/// <summary>What the receipt PDF prints.</summary>
public sealed record ReceiptModel(
    string ReceiptNo,
    DateOnly Date,
    string CustomerName,
    string CustomerPhone,
    string CarName,
    string? RegistrationNo,
    string BookingRef,
    string Kind,
    string Method,
    string? Reference,
    decimal Amount,
    decimal BalanceAfter,
    string OwnerName,
    string? OwnerCity,
    DateTimeOffset IssuedAt);

/// <summary>A simple titled document: key/value blocks, tables and paragraphs (manuals, invoices, ledgers).</summary>
public sealed record StatementModel(string Title, string Subtitle, IReadOnlyList<StatementSection> Sections);

public sealed record StatementSection(
    string Heading,
    IReadOnlyList<(string Label, string Value)>? Facts = null,
    IReadOnlyList<string>? TableHead = null,
    IReadOnlyList<string[]>? TableRows = null,
    IReadOnlyList<string>? Paragraphs = null);
public sealed record ReceiptLinkDto(string Url, DateTimeOffset ExpiresAt);
