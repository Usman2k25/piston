using Piston.Domain.Common;

namespace Piston.Domain.Costs;

/// <summary>
/// One car seen as a reseller's investment: what it cost to buy and run, what it earned on rent and,
/// once sold, what it sold for.
/// </summary>
public sealed record VehiclePosition(bool IsSold, Money? PurchasePrice, Money? SalePrice, Money RunningCost, decimal RentalIncome)
{
    /// <summary>Purchase price + every recorded cost (fuel, services, expenses).</summary>
    public Money Invested => (PurchasePrice ?? Money.Zero) + RunningCost;

    /// <summary>
    /// Sale price + rental income − invested. For a car still in stock this is the position so far
    /// (usually negative until it is sold), not a realised profit.
    /// </summary>
    public decimal Profit => CostCalculator.Profit(PurchasePrice, SalePrice, RentalIncome, RunningCost);
}

/// <summary>Totals over all of an owner's cars.</summary>
public sealed record PortfolioSummary(
    int Vehicles,
    int InStock,
    int Sold,
    Money TotalInvested,
    Money SalesRevenue,
    decimal RentalIncome,
    decimal RealisedProfit,
    Money StockValueAtCost);

public static class Portfolio
{
    /// <summary>
    /// Realised profit counts sold cars only. Stock value at cost = what is invested in cars not yet
    /// sold (purchase + running costs), i.e. the money currently tied up in stock.
    /// </summary>
    public static PortfolioSummary Summarise(IReadOnlyCollection<VehiclePosition> positions)
    {
        var sold = positions.Where(p => p.IsSold).ToList();
        var stock = positions.Where(p => !p.IsSold).ToList();

        return new PortfolioSummary(
            positions.Count,
            stock.Count,
            sold.Count,
            Money.Sum(positions.Select(p => p.Invested)),
            Money.Sum(sold.Select(p => p.SalePrice ?? Money.Zero)),
            positions.Sum(p => p.RentalIncome),
            sold.Sum(p => p.Profit),
            Money.Sum(stock.Select(p => p.Invested)));
    }
}
