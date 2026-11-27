using Piston.Domain.Common;

namespace Piston.Domain.Rentals;

/// <summary>
/// The money side of one booking, worked out from its payments. Pure calculation, no state.
/// Refunds are taken from the held deposit first (returning a deposit is not lost income);
/// only a refund larger than the deposits reduces income.
/// </summary>
public sealed record RentalLedger(
    Money Charged,
    Money DepositsReceived,
    Money RentReceived,
    Money ExtrasReceived,
    Money Refunded)
{
    /// <summary>Deposit money still held for the customer.</summary>
    public Money DepositHeld => DepositsReceived > Refunded ? DepositsReceived - Refunded : Money.Zero;

    /// <summary>The part of the refunds that went beyond the deposits, i.e. rent given back.</summary>
    public Money RefundedIncome => Refunded > DepositsReceived ? Refunded - DepositsReceived : Money.Zero;

    /// <summary>Rent + extras − refunded income. Can be negative only if more rent was refunded than received.</summary>
    public decimal Income => RentReceived.Amount + ExtrasReceived.Amount - RefundedIncome.Amount;

    /// <summary>What the customer still owes (negative = overpaid). Zero for a cancelled booking that was settled.</summary>
    public decimal BalanceDue => Charged.Amount - Income;

    public static RentalLedger For(RentalBooking booking)
    {
        Money Sum(PaymentKind kind) => Money.Sum(booking.Payments.Where(p => p.Kind == kind).Select(p => p.Amount));

        // A cancelled booking charges nothing; whatever was paid should be refunded.
        var charged = booking.Status == BookingStatus.Cancelled ? Money.Zero : booking.TotalAmount;
        return new RentalLedger(charged, Sum(PaymentKind.Deposit), Sum(PaymentKind.Rent), Sum(PaymentKind.Extra), Sum(PaymentKind.Refund));
    }
}
