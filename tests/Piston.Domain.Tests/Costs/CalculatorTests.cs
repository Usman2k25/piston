using Piston.Domain.Common;
using Piston.Domain.Costs;
using Piston.Domain.Records;

namespace Piston.Domain.Tests.Costs;

public class CalculatorTests
{
    private static readonly Guid Car = Guid.NewGuid();

    private static FuelEntry Fill(int day, int odo, decimal litres, decimal price, bool full = true) =>
        new(Car, new DateOnly(2026, 11, day), Kilometres.Of(odo), litres, Money.Of(price), full);

    [Fact]
    public void Full_to_full_economy_uses_fuel_added_after_the_first_full_tank()
    {
        var fills = new[]
        {
            Fill(1, 10_000, 35, 9_800),           // first full tank: start of measurement
            Fill(5, 10_200, 10, 2_800, full: false), // partial top-up, counted in the next interval
            Fill(9, 10_500, 25, 7_000),           // full again: 500 km on 35 L
        };

        var result = FuelEconomyCalculator.Calculate(fills);

        Assert.Equal(500, result.DistanceKm);
        Assert.Equal(35m, result.Litres);
        Assert.Equal(14.29m, result.KmPerLitre);
        Assert.Equal(19.6m, result.CostPerKm); // 9,800 / 500
    }

    [Fact]
    public void Economy_is_unknown_until_two_full_fills_exist()
    {
        var result = FuelEconomyCalculator.Calculate([Fill(1, 10_000, 35, 9_800)]);

        Assert.Null(result.KmPerLitre);
        Assert.Null(result.CostPerKm);
    }

    [Fact]
    public void Intervals_with_no_distance_are_skipped()
    {
        var fills = new[]
        {
            Fill(1, 10_000, 35, 9_800),
            Fill(2, 9_900, 30, 8_400),  // typo: lower odometer, skipped
            Fill(9, 10_400, 25, 7_000), // 500 km on 25 L
        };

        var result = FuelEconomyCalculator.Calculate(fills);

        Assert.Equal(500, result.DistanceKm);
        Assert.Equal(20m, result.KmPerLitre);
    }

    [Fact]
    public void Partial_fills_before_the_first_full_tank_are_not_measured()
    {
        var fills = new[]
        {
            Fill(1, 9_800, 15, 4_200, full: false), // unknown starting level: ignored
            Fill(3, 10_000, 30, 8_400),            // first full tank
            Fill(9, 10_450, 30, 8_400),            // 450 km on 30 L
        };

        var result = FuelEconomyCalculator.Calculate(fills);

        Assert.Equal(450, result.DistanceKm);
        Assert.Equal(30m, result.Litres);
        Assert.Equal(15m, result.KmPerLitre);
        Assert.Equal(18.67m, result.CostPerKm); // 8,400 / 450
    }

    [Fact]
    public void Two_full_fills_at_the_same_odometer_give_no_economy()
    {
        var result = FuelEconomyCalculator.Calculate([Fill(1, 10_000, 35, 9_800), Fill(2, 10_000, 5, 1_400)]);

        Assert.Equal(FuelEconomy.Empty, result);
    }

    [Fact]
    public void Distance_driven_ignores_flagged_rollback_readings()
    {
        var at = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero);
        var first = OdometerReading.Record(Car, Kilometres.Of(50_000), at, OdometerSource.Manual, null);
        var second = OdometerReading.Record(Car, Kilometres.Of(51_200), at.AddDays(10), OdometerSource.Fuel, first.ReadingKm);
        var rollback = OdometerReading.Record(Car, Kilometres.Of(20_000), at.AddDays(20), OdometerSource.Manual, second.ReadingKm);

        Assert.True(rollback.IsFlagged);
        Assert.Equal(1_200, CostCalculator.DistanceDriven([first, second, rollback]));
        Assert.Equal(0, CostCalculator.DistanceDriven([first]));
    }

    [Fact]
    public void Total_cost_adds_fuel_services_and_expenses()
    {
        var service = new ServiceRecord(Car, new DateOnly(2026, 11, 3), Kilometres.Of(10_100), ServiceType.Maintenance,
            ServiceCategory.Oil, "Oil change", Money.Of(1_500));
        service.AddItem("Engine oil 3L", 1, Money.Of(6_500), "Shell");
        service.AddItem("Oil filter", 1, Money.Of(1_200));
        var expense = new Expense(Car, new DateOnly(2026, 11, 4), ExpenseCategory.Washing, Money.Of(800));

        var cost = CostCalculator.TotalCost([Fill(1, 10_000, 35, 9_800)], [service], [expense]);

        Assert.Equal(Money.Of(9_200), service.TotalCost);
        Assert.Equal(Money.Of(19_800), cost.Total);
    }

    [Fact]
    public void Cost_per_km_is_null_when_the_car_has_not_moved()
    {
        Assert.Null(CostCalculator.CostPerKm(Money.Of(5_000), 0));
        Assert.Equal(2.5m, CostCalculator.CostPerKm(Money.Of(5_000), 2_000));
    }

    [Fact]
    public void Profit_can_be_a_loss()
    {
        var profit = CostCalculator.Profit(Money.Of(2_500_000), Money.Of(2_550_000), rentalIncome: 30_000, totalCost: Money.Of(120_000));

        Assert.Equal(-40_000m, profit); // 2,550,000 + 30,000 − 2,500,000 − 120,000
    }

    [Fact]
    public void Monthly_spend_groups_by_month_and_category()
    {
        var fuel = new[] { Fill(1, 10_000, 35, 9_800), Fill(20, 10_400, 30, 8_400) };
        var expense = new Expense(Car, new DateOnly(2026, 11, 4), ExpenseCategory.Parking, Money.Of(200));

        var months = CostCalculator.MonthlySpend(fuel, [], [expense]);

        Assert.Equal(2, months.Count);
        Assert.Equal(Money.Of(18_200), months.Single(m => m.Category == "Fuel").Amount);
    }
}
