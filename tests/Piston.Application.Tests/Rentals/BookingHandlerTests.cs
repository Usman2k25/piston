using Piston.Application.Common;
using Piston.Application.Costs;
using Piston.Application.Rentals;
using Piston.Application.Reselling;
using Piston.Domain.Common;
using Piston.Domain.Records;
using Piston.Domain.Rentals;
using Piston.Domain.Vehicles;

namespace Piston.Application.Tests.Rentals;

public class BookingHandlerTests
{
    private readonly Harness _h = new();

    private BookingLoader Loader(Guid? user = null) => new(_h.User(user), _h.Rentals, _h.Vehicles, _h.Notifications);

    private CreateBookingHandler Create(Guid? user = null) =>
        new(new CreateBookingValidator(), _h.User(user), _h.Vehicles, _h.Rentals, Loader(user), _h.Audit, _h.UnitOfWork);

    private ConfirmBookingHandler Confirm(Guid? user = null) => new(Loader(user), _h.Rentals, _h.Audit, _h.UnitOfWork, _h.Clock);

    private (Vehicle Car, Customer Renter) Setup(int minDays = 1)
    {
        var car = _h.AddCivic();
        var renter = new Customer(_h.Owner, "Ali Raza", "0300-1234567", "35202-1234567-1");
        _h.Rentals.Add(renter);
        _h.Rentals.Add(new VehicleRentalSettings(car.Id, Money.Of(8_000), Money.Of(20_000), minDays, "No smoking."));
        return (car, renter);
    }

    private static CreateBookingCommand Days(Guid car, Guid renter, int start, int end) =>
        new(car, renter, new DateOnly(2026, 12, start), new DateOnly(2026, 12, end), null, null);

    private async Task<BookingDto> ConfirmedAsync(Guid car, Guid renter, int start, int end)
    {
        var booking = (await Create().HandleAsync(Days(car, renter, start, end))).Value;
        return (await Confirm().HandleAsync(new ConfirmBookingCommand(booking.Id))).Value;
    }

    [Fact]
    public async Task A_booking_takes_rate_and_deposit_from_the_rental_settings()
    {
        var (car, renter) = Setup();

        var result = await Create().HandleAsync(Days(car.Id, renter.Id, 1, 4));

        Assert.True(result.IsSuccess);
        Assert.Equal(BookingStatus.Requested, result.Value.Status);
        Assert.Equal(8_000m, result.Value.DailyRate);
        Assert.Equal(20_000m, result.Value.Deposit);
        Assert.Equal(24_000m, result.Value.TotalAmount);
        Assert.Equal("Ali Raza", result.Value.CustomerName);
    }

    [Fact]
    public async Task Overlapping_a_confirmed_booking_is_a_conflict_but_back_to_back_is_fine()
    {
        var (car, renter) = Setup();
        await ConfirmedAsync(car.Id, renter.Id, 1, 4);

        var overlap = await Create().HandleAsync(Days(car.Id, renter.Id, 3, 6));
        var backToBack = await Create().HandleAsync(Days(car.Id, renter.Id, 4, 6));

        Assert.Equal("booking_overlap", overlap.Error?.Code);
        Assert.True(backToBack.IsSuccess);
    }

    [Fact]
    public async Task Two_requests_may_overlap_but_only_the_first_can_be_confirmed()
    {
        var (car, renter) = Setup();
        var first = (await Create().HandleAsync(Days(car.Id, renter.Id, 1, 4))).Value;
        var second = (await Create().HandleAsync(Days(car.Id, renter.Id, 2, 5))).Value;

        var a = await Confirm().HandleAsync(new ConfirmBookingCommand(first.Id));
        var b = await Confirm().HandleAsync(new ConfirmBookingCommand(second.Id));

        Assert.True(a.IsSuccess);
        Assert.Equal(ErrorType.Conflict, b.Error?.Type);
    }

    [Fact]
    public async Task Minimum_days_from_the_settings_are_enforced()
    {
        var (car, renter) = Setup(minDays: 3);

        var result = await Create().HandleAsync(Days(car.Id, renter.Id, 1, 3));

        Assert.Equal(ErrorType.Validation, result.Error?.Type);
    }

    [Fact]
    public async Task Another_owners_customer_or_car_is_not_found()
    {
        var (car, renter) = Setup();

        var asStranger = await Create(_h.Stranger).HandleAsync(Days(car.Id, renter.Id, 1, 4));

        Assert.Equal(ErrorType.NotFound, asStranger.Error?.Type);
    }

    [Fact]
    public async Task Check_out_and_return_record_readings_and_move_the_car_between_rented_and_available()
    {
        var (car, renter) = Setup();
        var booking = await ConfirmedAsync(car.Id, renter.Id, 1, 4);
        var checkOut = new CheckOutBookingHandler(new CheckOutBookingValidator(), Loader(), _h.Writer());
        var giveBack = new ReturnBookingHandler(new ReturnBookingValidator(), Loader(), _h.Writer());

        var outResult = await checkOut.HandleAsync(new CheckOutBookingCommand(booking.Id, 60_100, 75, "Small scratch on rear bumper"));
        Assert.Equal(VehicleStatus.Rented, car.Status);

        var backResult = await giveBack.HandleAsync(new ReturnBookingCommand(booking.Id, 60_640, 50, null, 3_000));

        Assert.True(outResult.IsSuccess);
        Assert.True(backResult.IsSuccess);
        Assert.Equal(VehicleStatus.AvailableForRent, car.Status);
        Assert.Equal(60_640, car.CurrentOdometerKm.Value);
        Assert.Equal([OdometerSource.RentalOut, OdometerSource.RentalReturn], _h.Records.Odometer.Select(r => r.Source));
        Assert.Equal(27_000m, backResult.Value.TotalAmount); // 3 × 8,000 + 3,000 extra
        Assert.Contains((_h.Owner, car.Id), _h.CostCache.Invalidated);
    }

    [Fact]
    public async Task A_booking_cannot_be_closed_while_money_is_owed()
    {
        var (car, renter) = Setup();
        var booking = await ConfirmedAsync(car.Id, renter.Id, 1, 4);
        await new CheckOutBookingHandler(new CheckOutBookingValidator(), Loader(), _h.Writer()).HandleAsync(new(booking.Id, 60_100, 75, null));
        await new ReturnBookingHandler(new ReturnBookingValidator(), Loader(), _h.Writer()).HandleAsync(new(booking.Id, 60_400, 75, null, 0));
        var pay = new AddPaymentHandler(new AddPaymentValidator(_h.Clock), Loader(), _h.Audit, _h.UnitOfWork, _h.Clock);
        var close = new CloseBookingHandler(Loader(), _h.Audit, _h.UnitOfWork, _h.Clock);
        var day = _h.Clock.Today;

        await pay.HandleAsync(new AddPaymentCommand(booking.Id, day, 10_000, PaymentMethod.Cash, PaymentKind.Rent, null));
        var tooEarly = await close.HandleAsync(new CloseBookingCommand(booking.Id));
        await pay.HandleAsync(new AddPaymentCommand(booking.Id, day, 14_000, PaymentMethod.BankTransfer, PaymentKind.Rent, "IBFT 991"));
        var closed = await close.HandleAsync(new CloseBookingCommand(booking.Id));

        Assert.Equal("balance_due", tooEarly.Error?.Code);
        Assert.Equal(BookingStatus.Closed, closed.Value.Status);
        Assert.Equal(0m, closed.Value.BalanceDue);
    }

    [Fact]
    public async Task A_car_with_a_confirmed_booking_cannot_be_sold()
    {
        var (car, renter) = Setup();
        await ConfirmedAsync(car.Id, renter.Id, 1, 4);
        var sell = new RecordSaleHandler(new RecordSaleValidator(_h.Clock), _h.User(), _h.Vehicles, _h.Rentals, _h.Mapper, _h.CostCache, _h.Audit, _h.UnitOfWork, _h.Notifications, _h.Clock);

        var result = await sell.HandleAsync(new RecordSaleCommand(car.Id, 2_700_000, _h.Clock.Today, "Bilal"));

        Assert.Equal("open_bookings", result.Error?.Code);
        Assert.False(car.IsSold);
    }

    [Fact]
    public async Task Profit_adds_rental_income_and_subtracts_purchase_and_running_costs()
    {
        var (car, renter) = Setup();
        car.RecordPurchase(Money.Of(2_500_000), new DateOnly(2026, 6, 1), "Dealer", _h.Clock.UtcNow);
        _h.Records.Add(new Expense(car.Id, new DateOnly(2026, 6, 5), ExpenseCategory.Registration, Money.Of(40_000)));
        var booking = new RentalBooking(car.Id, renter.Id, new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 4), Money.Of(8_000), Money.Of(20_000));
        booking.AddPayment(new DateOnly(2026, 7, 1), Money.Of(20_000), PaymentMethod.Cash, PaymentKind.Deposit, null, _h.Clock.UtcNow);
        booking.AddPayment(new DateOnly(2026, 7, 1), Money.Of(24_000), PaymentMethod.Cash, PaymentKind.Rent, null, _h.Clock.UtcNow);
        booking.AddPayment(new DateOnly(2026, 7, 4), Money.Of(20_000), PaymentMethod.Cash, PaymentKind.Refund, null, _h.Clock.UtcNow);
        _h.Rentals.Add(booking);
        car.RecordSale(Money.Of(2_650_000), new DateOnly(2026, 11, 1), "Bilal", _h.Clock.UtcNow);
        var profits = new ProfitCalculator(new CostSummaryService(_h.Records, _h.Clock), _h.Rentals);

        var profit = await new GetVehicleProfitHandler(_h.User(), _h.Vehicles, profits).HandleAsync(new GetVehicleProfitQuery(car.Id));
        var portfolio = await new GetPortfolioHandler(_h.User(), _h.Vehicles, _h.Rentals, profits).HandleAsync(new GetPortfolioQuery());

        Assert.Equal(24_000m, profit.Value.RentalIncome);    // the deposit came back, so it is not income
        Assert.Equal(134_000m, profit.Value.Profit);          // 2,650,000 + 24,000 − 2,500,000 − 40,000
        Assert.True(profit.Value.IsRealised);
        Assert.Equal(134_000m, portfolio.Value.RealisedProfit);
        Assert.Equal(0m, portfolio.Value.StockValueAtCost);
    }
}
