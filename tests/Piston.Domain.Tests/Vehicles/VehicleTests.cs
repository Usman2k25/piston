using Piston.Domain.Common;
using Piston.Domain.Records;
using Piston.Domain.Vehicles;

namespace Piston.Domain.Tests.Vehicles;

public class VehicleTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 10, 0, 0, TimeSpan.Zero);

    internal static Vehicle NewCultus(int odometer = 45_000) =>
        new(Guid.NewGuid(), "Suzuki", "Cultus", 2019, FuelType.Petrol, Transmission.Manual, Kilometres.Of(odometer), registrationNo: " lea-19-1234 ");

    [Fact]
    public void New_vehicle_is_owned_and_keeps_its_details()
    {
        var car = NewCultus();

        Assert.Equal(VehicleStatus.Owned, car.Status);
        Assert.Equal("LEA-19-1234", car.RegistrationNo);
        Assert.Equal("2019 Suzuki Cultus", car.DisplayName);
    }

    [Fact]
    public void Make_is_required()
    {
        Assert.Throws<DomainException>(() =>
            new Vehicle(Guid.NewGuid(), " ", "Cultus", 2019, FuelType.Petrol, Transmission.Manual, Kilometres.Zero));
    }

    [Fact]
    public void Recording_a_sale_marks_the_car_sold()
    {
        var car = NewCultus();
        car.RecordPurchase(Money.Of(2_500_000), new DateOnly(2026, 1, 10), "Dealer", Now);

        car.RecordSale(Money.Of(2_800_000), new DateOnly(2026, 11, 1), "Ali", Now);

        Assert.True(car.IsSold);
        Assert.Equal(Money.Of(2_800_000), car.SalePrice);
    }

    [Fact]
    public void A_car_cannot_be_sold_twice()
    {
        var car = NewCultus();
        car.RecordSale(Money.Of(2_800_000), new DateOnly(2026, 11, 1), null, Now);

        var ex = Assert.Throws<DomainException>(() => car.RecordSale(Money.Of(1), new DateOnly(2026, 11, 2), null, Now));
        Assert.Equal("vehicle_sold", ex.Code);
    }

    [Fact]
    public void Sale_date_cannot_be_before_purchase_date()
    {
        var car = NewCultus();
        car.RecordPurchase(Money.Of(2_500_000), new DateOnly(2026, 5, 1), null, Now);

        var ex = Assert.Throws<DomainException>(() => car.RecordSale(Money.Of(2_000_000), new DateOnly(2026, 4, 1), null, Now));
        Assert.Equal("sale_before_purchase", ex.Code);
    }

    [Fact]
    public void A_rented_car_cannot_be_sold()
    {
        var car = NewCultus();
        car.MarkRentedOut(Now);

        Assert.Throws<DomainException>(() => car.RecordSale(Money.Of(1), new DateOnly(2026, 11, 1), null, Now));
    }

    [Theory]
    [InlineData(VehicleStatus.Sold)]
    [InlineData(VehicleStatus.Rented)]
    public void Sold_and_Rented_cannot_be_set_by_hand(VehicleStatus status)
    {
        var car = NewCultus();

        Assert.Throws<DomainException>(() => car.ChangeStatus(status, Now));
    }

    [Fact]
    public void Owner_can_put_a_car_up_for_sale()
    {
        var car = NewCultus();

        car.ChangeStatus(VehicleStatus.ForSale, Now);

        Assert.Equal(VehicleStatus.ForSale, car.Status);
    }

    [Fact]
    public void Returning_from_rent_makes_the_car_available_again()
    {
        var car = NewCultus();
        car.MarkRentedOut(Now);

        car.MarkReturnedFromRent(Now);

        Assert.Equal(VehicleStatus.AvailableForRent, car.Status);
    }

    [Fact]
    public void Odometer_only_moves_forward()
    {
        var car = NewCultus(45_000);

        Assert.True(car.ApplyOdometer(Kilometres.Of(46_000), Now));
        Assert.False(car.ApplyOdometer(Kilometres.Of(40_000), Now));
        Assert.Equal(Kilometres.Of(46_000), car.CurrentOdometerKm);
    }

    [Fact]
    public void A_reading_lower_than_the_previous_one_is_flagged()
    {
        var vehicleId = Guid.NewGuid();

        var normal = OdometerReading.Record(vehicleId, Kilometres.Of(46_000), Now, OdometerSource.Manual, Kilometres.Of(45_000));
        var rollback = OdometerReading.Record(vehicleId, Kilometres.Of(30_000), Now, OdometerSource.Manual, Kilometres.Of(46_000));
        var first = OdometerReading.Record(vehicleId, Kilometres.Of(10), Now, OdometerSource.Manual, previous: null);

        Assert.False(normal.IsFlagged);
        Assert.True(rollback.IsFlagged);
        Assert.False(first.IsFlagged);
    }
}
