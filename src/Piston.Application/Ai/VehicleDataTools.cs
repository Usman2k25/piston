using System.Globalization;
using Piston.Application.Common;
using Piston.Application.Costs;
using Piston.Domain.Costs;
using Piston.Domain.Records;
using Piston.Domain.Vehicles;

namespace Piston.Application.Ai;

/// <summary>
/// Exact numbers the chat model may ask for while it answers ("function calling"). Everything here is
/// calculated in C# from the owner's own records; the model only reads the results. One instance is bound
/// to one owner and one car (already ownership-checked), so a tool can never reach another car.
/// Infrastructure exposes these methods to Semantic Kernel as the VehicleData plugin.
/// </summary>
public sealed class VehicleDataTools(Guid ownerId, Vehicle vehicle, ICostSummaryService costs, IRecordRepository records)
{
    private static readonly CultureInfo Numbers = CultureInfo.InvariantCulture;
    private readonly List<string> _used = [];

    /// <summary>Which tools the model called (shown as "exact numbers from ..." on the answer).</summary>
    public IReadOnlyList<string> Used => _used;

    public async Task<string> GetCostSummaryAsync(CancellationToken cancellationToken = default)
    {
        _used.Add("GetCostSummary");
        var c = await costs.GetAsync(ownerId, vehicle.Id, cancellationToken);
        return $"Car: {vehicle.DisplayName}. Total recorded cost {Rs(c.TotalCost)} (fuel {Rs(c.FuelCost)}, services {Rs(c.ServiceCost)}, " +
               $"other expenses {Rs(c.ExpenseCost)}). Distance recorded {Km(c.DistanceKm)}; cost per km " +
               $"{(c.CostPerKm is { } k ? "Rs " + k.ToString("0.##", Numbers) : "not enough data")}; fuel economy " +
               $"{(c.FuelEconomy.KmPerLitre is { } e ? e.ToString("0.##", Numbers) + " km/L" : "not enough full-tank fills")}. " +
               $"Flagged odometer readings: {c.FlaggedReadings}.";
    }

    /// <param name="category">A service category (Oil, Brakes, Tyres, ...) or words from the service title ("oil change", "battery").</param>
    public async Task<string> GetLastServiceAsync(string category, CancellationToken cancellationToken = default)
    {
        _used.Add("GetLastService");
        var services = await records.ListServicesAsync(vehicle.Id, cancellationToken);
        var term = (category ?? string.Empty).Trim();
        var match = services
            .Where(s => Enum.TryParse<ServiceCategory>(term, true, out var cat) ? s.Category == cat : Mentions(s, term))
            .MaxBy(s => s.Date);

        if (match is null)
        {
            return $"No service matching \"{term}\" is recorded for {vehicle.DisplayName}.";
        }

        var parts = match.Items.Count == 0 ? "no parts listed" : string.Join(", ", match.Items.Select(i => i.PartName));
        var kmSince = vehicle.CurrentOdometerKm.Value - match.OdometerKm.Value;
        return $"Last matching service: \"{match.Title}\" ({match.Type}, {match.Category}) on {match.Date.ToString("d MMM yyyy", Numbers)} at " +
               $"{Km(match.OdometerKm.Value)}{(match.Workshop is null ? string.Empty : " at " + match.Workshop)}; parts: {parts}; cost {Rs(match.TotalCost.Amount)}. " +
               $"The car has done {Km(kmSince)} since (current odometer {Km(vehicle.CurrentOdometerKm.Value)}).";
    }

    /// <param name="from">First day (yyyy-MM-dd) or null for all history.</param>
    /// <param name="to">Last day (yyyy-MM-dd) or null for today.</param>
    public async Task<string> GetFuelStatsAsync(DateOnly? from, DateOnly? to, CancellationToken cancellationToken = default)
    {
        _used.Add("GetFuelStats");
        var fuel = (await records.ListFuelAsync(vehicle.Id, cancellationToken))
            .Where(f => (from is null || f.Date >= from) && (to is null || f.Date <= to))
            .ToList();
        if (fuel.Count == 0)
        {
            return "No fuel entries in that period.";
        }

        var economy = FuelEconomyCalculator.Calculate(fuel);
        var range = $"{fuel.Min(f => f.Date).ToString("d MMM yyyy", Numbers)} to {fuel.Max(f => f.Date).ToString("d MMM yyyy", Numbers)}";
        return $"{fuel.Count} fills from {range}: {fuel.Sum(f => f.Litres).ToString("0.##", Numbers)} L for {Rs(fuel.Sum(f => f.TotalPrice.Amount))}; " +
               $"average price Rs {(fuel.Sum(f => f.TotalPrice.Amount) / fuel.Sum(f => f.Litres)).ToString("0.##", Numbers)}/L; " +
               $"economy {(economy.KmPerLitre is { } e ? e.ToString("0.##", Numbers) + " km/L over " + Km(economy.DistanceKm) : "not measurable (needs two full-tank fills)")}.";
    }

    private static readonly HashSet<string> Filler = new(StringComparer.OrdinalIgnoreCase)
    {
        "the", "my", "last", "service", "change", "changed", "replace", "replaced", "replacement", "new", "and", "for",
    };

    /// <summary>"oil change" matches a record whose title, category, parts or notes mention "oil".</summary>
    private static bool Mentions(ServiceRecord s, string term) =>
        term.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length > 2 && !Filler.Contains(w)).Any(word =>
            s.Title.Contains(word, StringComparison.OrdinalIgnoreCase)
            || s.Category.ToString().Contains(word, StringComparison.OrdinalIgnoreCase)
            || s.Items.Any(i => i.PartName.Contains(word, StringComparison.OrdinalIgnoreCase))
            || (s.Description?.Contains(word, StringComparison.OrdinalIgnoreCase) ?? false));

    private static string Rs(decimal amount) => "Rs " + amount.ToString("N0", Numbers);

    private static string Km(int km) => km.ToString("N0", Numbers) + " km";
}

/// <summary>Creates tools bound to one (already ownership-checked) car.</summary>
public sealed class VehicleDataToolsFactory(ICostSummaryService costs, IRecordRepository records)
{
    public VehicleDataTools Create(Guid ownerId, Vehicle vehicle) => new(ownerId, vehicle, costs, records);
}
