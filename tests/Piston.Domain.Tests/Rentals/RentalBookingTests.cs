using Piston.Domain.Common;
using Piston.Domain.Costs;
using Piston.Domain.Rentals;

namespace Piston.Domain.Tests.Rentals;

public class RentalBookingTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 10, 0, 0, TimeSpan.Zero);

    private static RentalBooking Booking(int startDay, int endDay) =>
        new(Guid.NewGuid(), Guid.NewGuid(), new DateOnly(2026, 12, startDay), new DateOnly(2026, 12, endDay), Money.Of(8_000), Money.Of(20_000));

    [Fact]
    public void Total_is_days_times_rate()
    {
        var booking = Booking(1, 4);

        Assert.Equal(3, booking.Days);
        Assert.Equal(Money.Of(24_000), booking.TotalAmount);
    }

    [Fact]
    public void End_date_must_be_after_start_date()
    {
        Assert.Throws<DomainException>(() => Booking(5, 5));
    }

    [Fact]
    public void Full_life_cycle_runs_in_order()
    {
        var booking = Booking(1, 4);

        booking.Confirm(Now);
        booking.CheckOut(Kilometres.Of(50_000), 75, "Small scratch rear bumper", Now);
        booking.Return(Kilometres.Of(50_600), 50, null, Money.Of(2_000), Now);
        booking.Close(Now);

        Assert.Equal(BookingStatus.Closed, booking.Status);
        Assert.Equal(Money.Of(26_000), booking.TotalAmount); // 3 × 8,000 + 2,000 extra
    }

    [Fact]
    public void Cannot_check_out_before_confirming()
    {
        var booking = Booking(1, 4);

        var ex = Assert.Throws<DomainException>(() => booking.CheckOut(Kilometres.Of(1), 50, null, Now));
        Assert.Equal("invalid_booking_state", ex.Code);
    }

    [Fact]
    public void Return_odometer_cannot_be_lower_than_check_out()
    {
        var booking = Booking(1, 4);
        booking.Confirm(Now);
        booking.CheckOut(Kilometres.Of(50_000), 75, null, Now);

        Assert.Throws<DomainException>(() => booking.Return(Kilometres.Of(49_000), 50, null, Money.Zero, Now));
    }

    [Fact]
    public void A_checked_out_booking_cannot_be_cancelled()
    {
        var booking = Booking(1, 4);
        booking.Confirm(Now);
        booking.CheckOut(Kilometres.Of(50_000), 75, null, Now);

        Assert.Throws<DomainException>(() => booking.Cancel(Now));
    }

    [Theory]
    [InlineData(2, 6, true)]   // overlaps the middle
    [InlineData(4, 8, false)]  // starts the day the car comes back
    [InlineData(1, 2, true)]   // inside
    [InlineData(10, 12, false)] // later
    public void Overlap_uses_half_open_dates(int start, int end, bool expected)
    {
        var existing = Booking(1, 4);
        existing.Confirm(Now);

        var clash = RentalBooking.ClashesWithAny([existing], new DateOnly(2026, 12, start), new DateOnly(2026, 12, end));

        Assert.Equal(expected, clash);
    }

    [Fact]
    public void Requested_and_cancelled_bookings_do_not_block_the_calendar()
    {
        var requested = Booking(1, 4);
        var cancelled = Booking(1, 4);
        cancelled.Cancel(Now);

        Assert.False(RentalBooking.ClashesWithAny([requested, cancelled], new DateOnly(2026, 12, 2), new DateOnly(2026, 12, 3)));
    }

    [Fact]
    public void Rental_income_counts_rent_and_extras_but_not_deposits_and_refunds_come_from_the_deposit_first()
    {
        var booking = Booking(1, 4);
        var day = new DateOnly(2026, 12, 1);
        booking.AddPayment(day, Money.Of(20_000), PaymentMethod.Cash, PaymentKind.Deposit, null, Now);
        booking.AddPayment(day, Money.Of(24_000), PaymentMethod.Cash, PaymentKind.Rent, null, Now);
        booking.AddPayment(day, Money.Of(2_000), PaymentMethod.BankTransfer, PaymentKind.Extra, "IBFT 123", Now);
        booking.AddPayment(day, Money.Of(20_000), PaymentMethod.Cash, PaymentKind.Refund, null, Now); // deposit back

        var ledger = RentalLedger.For(booking);

        Assert.Equal(26_000m, CostCalculator.RentalIncome([booking]));
        Assert.Equal(Money.Zero, ledger.DepositHeld);
        Assert.Equal(-2_000m, ledger.BalanceDue); // charged 24,000, received 26,000 (the extra was not charged)
    }

    [Fact]
    public void A_refund_larger_than_the_deposit_reduces_income()
    {
        var booking = Booking(1, 4);
        var day = new DateOnly(2026, 12, 1);
        booking.AddPayment(day, Money.Of(10_000), PaymentMethod.Cash, PaymentKind.Deposit, null, Now);
        booking.AddPayment(day, Money.Of(24_000), PaymentMethod.Cash, PaymentKind.Rent, null, Now);
        booking.AddPayment(day, Money.Of(18_000), PaymentMethod.Cash, PaymentKind.Refund, null, Now);

        var ledger = RentalLedger.For(booking);

        Assert.Equal(16_000m, ledger.Income);   // 24,000 − (18,000 − 10,000)
        Assert.Equal(8_000m, ledger.BalanceDue); // 24,000 charged − 16,000 kept
    }

    [Fact]
    public void Balance_due_is_total_minus_income_and_the_deposit_is_held()
    {
        var booking = Booking(1, 4); // 3 days × 8,000
        var day = new DateOnly(2026, 12, 1);
        booking.AddPayment(day, Money.Of(20_000), PaymentMethod.Cash, PaymentKind.Deposit, null, Now);
        booking.AddPayment(day, Money.Of(10_000), PaymentMethod.Cash, PaymentKind.Rent, null, Now);

        var ledger = RentalLedger.For(booking);

        Assert.Equal(14_000m, ledger.BalanceDue);
        Assert.Equal(Money.Of(20_000), ledger.DepositHeld);
    }
}
