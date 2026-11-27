using Piston.Domain.Common;
using Piston.Domain.Costs;

namespace Piston.Domain.Tests.Costs;

public class PortfolioTests
{
    [Fact]
    public void Profit_of_a_sold_car_matches_a_hand_calculation()
    {
        // Bought 2,500,000; spent 85,000 on prep; earned 36,000 renting it; sold 2,750,000.
        var civic = new VehiclePosition(true, Money.Of(2_500_000), Money.Of(2_750_000), Money.Of(85_000), 36_000);

        Assert.Equal(Money.Of(2_585_000), civic.Invested);
        Assert.Equal(201_000m, civic.Profit); // 2,750,000 + 36,000 − 2,500,000 − 85,000
    }

    [Fact]
    public void Portfolio_splits_realised_profit_from_stock_at_cost()
    {
        var sold = new VehiclePosition(true, Money.Of(2_500_000), Money.Of(2_750_000), Money.Of(85_000), 36_000);
        var inStock = new VehiclePosition(false, Money.Of(1_800_000), null, Money.Of(40_000), 12_000);
        var noPrice = new VehiclePosition(false, null, null, Money.Of(5_000), 0);

        var summary = Portfolio.Summarise([sold, inStock, noPrice]);

        Assert.Equal(3, summary.Vehicles);
        Assert.Equal(2, summary.InStock);
        Assert.Equal(1, summary.Sold);
        Assert.Equal(Money.Of(4_430_000), summary.TotalInvested);   // 2,585,000 + 1,840,000 + 5,000
        Assert.Equal(Money.Of(2_750_000), summary.SalesRevenue);
        Assert.Equal(48_000m, summary.RentalIncome);
        Assert.Equal(201_000m, summary.RealisedProfit);              // only the sold car counts
        Assert.Equal(Money.Of(1_845_000), summary.StockValueAtCost);
    }

    [Fact]
    public void Empty_portfolio_is_all_zero()
    {
        var summary = Portfolio.Summarise([]);

        Assert.Equal(0, summary.Vehicles);
        Assert.Equal(Money.Zero, summary.TotalInvested);
        Assert.Equal(0m, summary.RealisedProfit);
    }
}
