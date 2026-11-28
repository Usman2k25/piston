using System.Globalization;
using Piston.Domain.Costs;
using Piston.Domain.Records;

namespace Piston.Domain.Insights;

public enum InsightSeverity
{
    Info,
    Warning,
    Alert,
}

/// <summary>
/// One fact about a car, found by a rule in plain C#. <see cref="Detail"/> already holds the numbers, so
/// the app is useful with the AI switched off; the AI only rewrites the facts in friendlier words.
/// </summary>
public sealed record Insight(string Code, InsightSeverity Severity, string Title, string Detail);

/// <summary>Everything the rules may look at for one car.</summary>
public sealed record InsightInput(
    IReadOnlyList<FuelEntry> Fuel,
    IReadOnlyList<ServiceRecord> Services,
    IReadOnlyList<Expense> Expenses,
    IReadOnlyList<OdometerReading> Readings,
    DateOnly Today);

/// <summary>
/// One kind of insight. Adding a new insight means adding a class that implements this, nothing else
/// changes (Open/Closed): <see cref="InsightEngine.DefaultRules"/> lists them and the engine runs them all.
/// </summary>
public interface IInsightRule
{
    IEnumerable<Insight> Evaluate(InsightInput input);
}

/// <summary>Runs every rule and sorts the facts: alerts first.</summary>
public sealed class InsightEngine(IEnumerable<IInsightRule> rules)
{
    public static IReadOnlyList<IInsightRule> DefaultRules { get; } =
    [
        new OdometerRollbackRule(),
        new RepeatedRepairRule(),
        new ServiceGapRule(),
        new FuelEconomyDropRule(),
        new CostIncreaseRule(),
    ];

    public static InsightEngine Default { get; } = new(DefaultRules);

    public IReadOnlyList<Insight> Evaluate(InsightInput input) =>
        rules.SelectMany(r => r.Evaluate(input))
            .OrderByDescending(i => i.Severity)
            .ThenBy(i => i.Code, StringComparer.Ordinal)
            .ToList();

    internal static readonly CultureInfo Numbers = CultureInfo.InvariantCulture;

    internal static string Day(DateOnly d) => d.ToString("d MMM yyyy", Numbers);

    internal static string Rs(decimal amount) => "Rs " + amount.ToString("N0", Numbers);
}

/// <summary>Any odometer reading lower than the one before it (typo, meter change or tampering).</summary>
public sealed class OdometerRollbackRule : IInsightRule
{
    public IEnumerable<Insight> Evaluate(InsightInput input)
    {
        var flagged = input.Readings.Where(r => r.IsFlagged).OrderBy(r => r.RecordedAt).ToList();
        if (flagged.Count == 0)
        {
            yield break;
        }

        var dates = string.Join(", ", flagged.Take(3).Select(r => InsightEngine.Day(DateOnly.FromDateTime(r.RecordedAt.UtcDateTime))));
        yield return new Insight(
            "odometer_rollback",
            InsightSeverity.Alert,
            "Odometer went backwards",
            $"{flagged.Count} reading(s) are lower than the reading before them ({dates}). Check for a typo or a replaced meter; buyers will ask about it.");
    }
}

/// <summary>Two or more repairs in the same category within <see cref="WindowMonths"/> months.</summary>
public sealed class RepeatedRepairRule : IInsightRule
{
    public const int WindowMonths = 12;

    public IEnumerable<Insight> Evaluate(InsightInput input)
    {
        var since = input.Today.AddMonths(-WindowMonths);
        var groups = input.Services
            .Where(s => s.Type == ServiceType.Repair && s.Date >= since)
            .GroupBy(s => s.Category)
            .Where(g => g.Count() >= 2)
            .OrderBy(g => g.Key);

        foreach (var g in groups)
        {
            var total = g.Sum(s => s.TotalCost.Amount);
            var titles = string.Join("; ", g.OrderBy(s => s.Date).Select(s => $"{InsightEngine.Day(s.Date)} {s.Title}"));
            yield return new Insight(
                $"repeated_repair_{g.Key.ToString().ToLowerInvariant()}",
                g.Count() >= 3 ? InsightSeverity.Alert : InsightSeverity.Warning,
                $"Repeated {g.Key} repairs",
                $"{g.Count()} {g.Key} repairs in the last {WindowMonths} months costing {InsightEngine.Rs(total)} in total ({titles}). The root cause may not be fixed yet.");
        }
    }
}

/// <summary>The last maintenance service is more than <see cref="MaxGapMonths"/> months old.</summary>
public sealed class ServiceGapRule : IInsightRule
{
    public const int MaxGapMonths = 6;

    public IEnumerable<Insight> Evaluate(InsightInput input)
    {
        var last = input.Services.Where(s => s.Type == ServiceType.Maintenance).MaxBy(s => s.Date);
        if (last is null)
        {
            if (input.Services.Count > 0 || input.Fuel.Count > 0)
            {
                yield return new Insight("no_maintenance", InsightSeverity.Info, "No maintenance recorded",
                    "There is no maintenance service on record yet. Add the last oil change or service so reminders and the passport are complete.");
            }

            yield break;
        }

        if (last.Date.AddMonths(MaxGapMonths) < input.Today)
        {
            var months = ((input.Today.Year - last.Date.Year) * 12) + input.Today.Month - last.Date.Month;
            yield return new Insight(
                "service_gap",
                InsightSeverity.Warning,
                "Service overdue by time",
                $"The last maintenance was \"{last.Title}\" on {InsightEngine.Day(last.Date)} at {last.OdometerKm.Value.ToString("N0", InsightEngine.Numbers)} km, {months} months ago (more than {MaxGapMonths}).");
        }
    }
}

/// <summary>The latest full-to-full fuel economy is more than <see cref="DropPercent"/>% below the earlier average.</summary>
public sealed class FuelEconomyDropRule : IInsightRule
{
    public const decimal DropPercent = 15m;

    public IEnumerable<Insight> Evaluate(InsightInput input)
    {
        var ordered = input.Fuel.OrderBy(f => f.Date).ThenBy(f => f.OdometerKm.Value).ToList();
        var fullIndexes = ordered.Select((f, i) => (f, i)).Where(x => x.f.IsFullTank).Select(x => x.i).ToList();
        if (fullIndexes.Count < 3)
        {
            yield break; // needs at least two earlier intervals' worth of data plus the latest one
        }

        var previousFull = fullIndexes[^2];
        var baseline = FuelEconomyCalculator.Calculate(ordered.Take(previousFull + 1));
        var latest = FuelEconomyCalculator.Calculate(ordered.Skip(previousFull).Take(fullIndexes[^1] - previousFull + 1));
        if (baseline.KmPerLitre is not { } before || latest.KmPerLitre is not { } now || before <= 0)
        {
            yield break;
        }

        var drop = decimal.Round((before - now) / before * 100, 1);
        if (drop > DropPercent)
        {
            yield return new Insight(
                "fuel_economy_drop",
                drop > 30 ? InsightSeverity.Alert : InsightSeverity.Warning,
                "Fuel economy dropped",
                $"The latest tank gave {now.ToString("0.#", InsightEngine.Numbers)} km/L against an earlier average of {before.ToString("0.#", InsightEngine.Numbers)} km/L ({drop.ToString("0.#", InsightEngine.Numbers)}% lower). Tyre pressure, air filter, spark plugs or driving conditions are common causes.");
        }
    }
}

/// <summary>Last full month's spend is more than <see cref="IncreasePercent"/>% above the month before (and at least Rs 5,000 more).</summary>
public sealed class CostIncreaseRule : IInsightRule
{
    public const decimal IncreasePercent = 25m;
    public const decimal MinIncrease = 5_000m;

    public IEnumerable<Insight> Evaluate(InsightInput input)
    {
        var lastMonth = input.Today.AddMonths(-1);
        var monthBefore = input.Today.AddMonths(-2);
        var spend = CostCalculator.MonthlySpend(input.Fuel, input.Services, input.Expenses);
        decimal Total(DateOnly m) => spend.Where(s => s.Year == m.Year && s.Month == m.Month).Sum(s => s.Amount.Amount);

        var last = Total(lastMonth);
        var before = Total(monthBefore);
        if (before <= 0 || last - before < MinIncrease)
        {
            yield break;
        }

        var increase = decimal.Round((last - before) / before * 100, 0);
        if (increase > IncreasePercent)
        {
            var biggest = spend.Where(s => s.Year == lastMonth.Year && s.Month == lastMonth.Month).MaxBy(s => s.Amount.Amount);
            yield return new Insight(
                "cost_increase",
                InsightSeverity.Info,
                "Spending went up",
                $"{lastMonth.ToString("MMMM", InsightEngine.Numbers)} cost {InsightEngine.Rs(last)} against {InsightEngine.Rs(before)} in {monthBefore.ToString("MMMM", InsightEngine.Numbers)} (+{increase.ToString("0", InsightEngine.Numbers)}%). Biggest category: {biggest?.Category ?? "—"}.");
        }
    }
}
