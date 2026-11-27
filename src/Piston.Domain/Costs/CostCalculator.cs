using Piston.Domain.Common;
using Piston.Domain.Records;
using Piston.Domain.Rentals;

namespace Piston.Domain.Costs;

/// <summary>Running cost of a car split by kind. Total = fuel + services (labour + parts) + expenses.</summary>
public sealed record CostBreakdown(Money Fuel, Money Services, Money Expenses)
{
    public Money Total => Fuel + Services + Expenses;
}

/// <summary>Spend in one calendar month for one category name ("Fuel", "Service", "Insurance", ...).</summary>
public sealed record MonthlySpend(int Year, int Month, string Category, Money Amount);

/// <summary>
/// All money sums the app shows. Pure functions over records: easy to test, and the AI never
/// invents these numbers; it reads them from here.
/// </summary>
public static class CostCalculator
{
    public static CostBreakdown TotalCost(
        IEnumerable<FuelEntry> fuel,
        IEnumerable<ServiceRecord> services,
        IEnumerable<Expense> expenses) =>
        new(
            Money.Sum(fuel.Select(f => f.TotalPrice)),
            Money.Sum(services.Select(s => s.TotalCost)),
            Money.Sum(expenses.Select(e => e.Amount)));

    /// <summary>Cost per km over a distance; null when the car has not been driven (no division by zero).</summary>
    public static decimal? CostPerKm(Money totalCost, int distanceKm) =>
        distanceKm > 0 ? decimal.Round(totalCost.Amount / distanceKm, 2) : null;

    /// <summary>Distance driven between the lowest and highest unflagged reading.</summary>
    public static int DistanceDriven(IEnumerable<OdometerReading> readings)
    {
        var values = readings.Where(r => !r.IsFlagged).Select(r => r.ReadingKm.Value).ToList();
        return values.Count < 2 ? 0 : values.Max() - values.Min();
    }

    public static IReadOnlyList<MonthlySpend> MonthlySpend(
        IEnumerable<FuelEntry> fuel,
        IEnumerable<ServiceRecord> services,
        IEnumerable<Expense> expenses)
    {
        var lines = fuel.Select(f => (f.Date, Category: "Fuel", f.TotalPrice))
            .Concat(services.Select(s => (s.Date, Category: "Service", s.TotalCost)))
            .Concat(expenses.Select(e => (e.Date, Category: e.Category.ToString(), e.Amount)));

        return lines
            .GroupBy(l => (l.Date.Year, l.Date.Month, l.Category))
            .Select(g => new MonthlySpend(g.Key.Year, g.Key.Month, g.Key.Category, Money.Sum(g.Select(l => l.Item3))))
            .OrderBy(m => m.Year).ThenBy(m => m.Month).ThenBy(m => m.Category)
            .ToList();
    }

    /// <summary>Rental income = rent + extra payments − refunds. Deposits are held money, not income.</summary>
    public static decimal RentalIncome(IEnumerable<RentalPayment> payments)
    {
        var income = 0m;
        foreach (var p in payments)
        {
            income += p.Kind switch
            {
                PaymentKind.Rent or PaymentKind.Extra => p.Amount.Amount,
                PaymentKind.Refund => -p.Amount.Amount,
                _ => 0m,
            };
        }

        return income;
    }

    /// <summary>
    /// Reseller profit = sale price + rental income − (purchase price + all recorded costs).
    /// Can be negative (a loss). Missing purchase/sale prices count as zero.
    /// </summary>
    public static decimal Profit(Money? purchasePrice, Money? salePrice, decimal rentalIncome, Money totalCost) =>
        (salePrice?.Amount ?? 0m) + rentalIncome - (purchasePrice?.Amount ?? 0m) - totalCost.Amount;
}
