using Piston.Contracts.Records;

namespace Piston.Contracts.Vehicles;

public enum TimelineEntryKind
{
    Purchase,
    Odometer,
    Fuel,
    Service,
    Expense,
    Sale,
}

public sealed record TimelineEntryResponse(
    DateOnly Date,
    TimelineEntryKind Kind,
    Guid? RecordId,
    string Title,
    string? Detail,
    decimal? Amount,
    int? OdometerKm,
    EvidenceLevel Evidence,
    bool IsFlagged,
    int DocumentCount);

public sealed record FuelEconomyResponse(int DistanceKm, decimal Litres, decimal Cost, decimal? KmPerLitre, decimal? CostPerKm);

public sealed record MonthlySpendResponse(int Year, int Month, string Category, decimal Amount);

/// <summary>All money in PKR. Null km/L or cost/km = not enough data yet. <see cref="CalculatedAt"/> shows caching.</summary>
public sealed record CostSummaryResponse(
    Guid VehicleId,
    decimal FuelCost,
    decimal ServiceCost,
    decimal ExpenseCost,
    decimal TotalCost,
    int DistanceKm,
    decimal? CostPerKm,
    FuelEconomyResponse FuelEconomy,
    IReadOnlyList<MonthlySpendResponse> MonthlySpend,
    int FlaggedReadings,
    DateTimeOffset CalculatedAt);
