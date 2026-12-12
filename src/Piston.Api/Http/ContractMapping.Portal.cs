using Piston.Application.Rentals;
using Piston.Contracts.Rentals;
using DRe = Piston.Domain.Rentals;

namespace Piston.Api.Http;

// Customer portal: cars to rent, my bookings, paying.
public static partial class ContractMapping
{
    public static RentableCarResponse ToResponse(this RentableCarDto c) => new(
        c.VehicleId, c.Name, c.Make, c.Model, c.Year, c.Variant, c.Colour, c.FuelType, c.Transmission, c.OdometerKm, c.PhotoUrl,
        c.DailyRate, c.Deposit, c.MinDays, c.Terms, c.OwnerName, c.OwnerCity, c.OwnerPhone,
        c.Blocked.Select(b => new BlockedDaysResponse(b.StartDate, b.EndDate)).ToList());

    public static MyBookingResponse ToResponse(this MyBookingDto b) => new(
        b.Booking.ToResponse(), b.PhotoUrl, b.OwnerName, b.OwnerPhone, b.DepositDue, b.AmountDueNow, b.CanPay, b.CanCancel);

    public static PayBookingCommand ToCommand(this PayRequest r, Guid bookingId) => new(
        bookingId, MapEnum<PaymentMethod, DRe.PaymentMethod>(r.Method), r.Amount, r.CardNumber, r.CardHolder, r.Expiry, r.Cvv, r.WalletNumber, r.WalletPin);
}
