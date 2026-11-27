using Piston.Domain.Common;
using Piston.Domain.Records;

namespace Piston.Domain.Costs;

/// <summary>Fuel economy over a set of fills. Null values mean "not enough full-tank data yet".</summary>
public sealed record FuelEconomy(int DistanceKm, decimal Litres, Money Cost, decimal? KmPerLitre, decimal? CostPerKm)
{
    public static FuelEconomy Empty { get; } = new(0, 0, Money.Zero, null, null);
}

/// <summary>
/// Full-to-full method: between two full-tank fills, the fuel burned is everything put in after the
/// first full fill up to and including the second. distance = odo(second) − odo(first);
/// km/L = Σ distance ÷ Σ litres. Intervals whose distance is ≤ 0 (typos, rollbacks) are skipped.
/// Only calculates; it does not load or save anything (Single Responsibility).
/// </summary>
public static class FuelEconomyCalculator
{
    public static FuelEconomy Calculate(IEnumerable<FuelEntry> entries)
    {
        var ordered = entries
            .OrderBy(e => e.Date)
            .ThenBy(e => e.OdometerKm.Value)
            .ToList();

        var distance = 0;
        var litres = 0m;
        var cost = Money.Zero;

        FuelEntry? lastFull = null;
        var litresSinceFull = 0m;
        var costSinceFull = Money.Zero;

        foreach (var entry in ordered)
        {
            if (lastFull is null)
            {
                // Fills before the first full tank cannot be measured.
                if (entry.IsFullTank)
                {
                    lastFull = entry;
                }

                continue;
            }

            litresSinceFull += entry.Litres;
            costSinceFull += entry.TotalPrice;

            if (!entry.IsFullTank)
            {
                continue;
            }

            var interval = Kilometres.Between(lastFull.OdometerKm, entry.OdometerKm);
            if (interval > 0)
            {
                distance += interval;
                litres += litresSinceFull;
                cost += costSinceFull;
            }

            lastFull = entry;
            litresSinceFull = 0;
            costSinceFull = Money.Zero;
        }

        if (distance == 0 || litres == 0)
        {
            return FuelEconomy.Empty;
        }

        return new FuelEconomy(
            distance,
            litres,
            cost,
            decimal.Round(distance / litres, 2),
            decimal.Round(cost.Amount / distance, 2));
    }
}
