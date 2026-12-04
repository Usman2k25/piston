using Piston.Domain.Common;
using Piston.Domain.Records;
using Piston.Domain.Vehicles;

namespace Piston.Domain.Tests.Records;

public class OdometerHistoryTests
{
    private static readonly Guid Car = Guid.NewGuid();
    private static readonly DateTimeOffset Start = new(2026, 6, 1, 7, 0, 0, TimeSpan.Zero);

    private static OdometerReading At(int day, int km, Kilometres? previous = null) =>
        OdometerReading.Record(Car, Kilometres.Of(km), Start.AddDays(day), OdometerSource.Manual, previous);

    [Fact]
    public void Correcting_a_typo_removes_the_flag_from_the_reading_after_it()
    {
        var first = At(0, 60_000);
        var typo = At(10, 96_000, first.ReadingKm);      // should have been 61,000
        var next = At(20, 62_000, typo.ReadingKm);         // flagged because of the typo
        Assert.True(next.IsFlagged);

        typo.Correct(Kilometres.Of(61_000), typo.RecordedAt, Start.AddDays(21));
        var highest = OdometerHistory.Reflag([first, typo, next]);

        Assert.All(new[] { first, typo, next }, r => Assert.False(r.IsFlagged));
        Assert.Equal(62_000, highest!.Value.Value);
    }

    [Fact]
    public void Reflag_uses_time_order_not_list_order()
    {
        var later = At(20, 59_000);
        var earlier = At(10, 60_000);

        OdometerHistory.Reflag([later, earlier]);

        Assert.False(earlier.IsFlagged);
        Assert.True(later.IsFlagged);
    }

    [Fact]
    public void Reflag_of_no_readings_returns_null()
    {
        Assert.Null(OdometerHistory.Reflag([]));
    }

    [Fact]
    public void ResetOdometer_can_lower_the_car_after_a_wrong_reading_is_removed()
    {
        var car = new Vehicle(Guid.NewGuid(), "Honda", "Civic", 2018, FuelType.Petrol, Transmission.Automatic, Kilometres.Of(96_000));

        car.ResetOdometer(Kilometres.Of(62_000), Start);

        Assert.Equal(62_000, car.CurrentOdometerKm.Value);
        Assert.False(car.ApplyOdometer(Kilometres.Of(61_000), Start)); // ApplyOdometer still never lowers it
    }
}
