using Piston.Application.Common;
using Piston.Domain.Costs;

namespace Piston.Application.Costs;

public sealed record FuelEconomyDto(int DistanceKm, decimal Litres, decimal Cost, decimal? KmPerLitre, decimal? CostPerKm);

public sealed record MonthlySpendDto(int Year, int Month, string Category, decimal Amount);

/// <summary>Every running-cost number of one car. All of it is calculated in C# (Domain calculators).</summary>
public sealed record CostSummaryDto(
    Guid VehicleId,
    decimal FuelCost,
    decimal ServiceCost,
    decimal ExpenseCost,
    decimal TotalCost,
    int DistanceKm,
    decimal? CostPerKm,
    FuelEconomyDto FuelEconomy,
    IReadOnlyList<MonthlySpendDto> MonthlySpend,
    int FlaggedReadings,
    DateTimeOffset CalculatedAt);

/// <summary>
/// Cost numbers for one car. Two interchangeable implementations (Liskov): <see cref="CostSummaryService"/>
/// calculates from the records; the cached decorator in Infrastructure keeps the answer for 2 minutes.
/// Callers must already have checked that the owner owns the car.
/// </summary>
public interface ICostSummaryService
{
    Task<CostSummaryDto> GetAsync(Guid ownerId, Guid vehicleId, CancellationToken cancellationToken = default);
}

/// <summary>Every record write calls this after saving, so the next cost summary is recalculated.</summary>
public interface ICostCacheInvalidator
{
    void Invalidate(Guid ownerId, Guid vehicleId);
}

/// <summary>Loads a car's records and runs the Domain calculators. Only calculates; never caches (Single Responsibility).</summary>
public sealed class CostSummaryService(IRecordRepository records, IClock clock) : ICostSummaryService
{
    public async Task<CostSummaryDto> GetAsync(Guid ownerId, Guid vehicleId, CancellationToken cancellationToken = default)
    {
        var fuel = await records.ListFuelAsync(vehicleId, cancellationToken);
        var services = await records.ListServicesAsync(vehicleId, cancellationToken);
        var expenses = await records.ListExpensesAsync(vehicleId, cancellationToken);
        var readings = await records.ListOdometerAsync(vehicleId, cancellationToken);

        var total = CostCalculator.TotalCost(fuel, services, expenses);
        var distance = CostCalculator.DistanceDriven(readings);
        var economy = FuelEconomyCalculator.Calculate(fuel);

        return new CostSummaryDto(
            vehicleId,
            total.Fuel.Amount,
            total.Services.Amount,
            total.Expenses.Amount,
            total.Total.Amount,
            distance,
            CostCalculator.CostPerKm(total.Total, distance),
            new FuelEconomyDto(economy.DistanceKm, economy.Litres, economy.Cost.Amount, economy.KmPerLitre, economy.CostPerKm),
            CostCalculator.MonthlySpend(fuel, services, expenses)
                .Select(m => new MonthlySpendDto(m.Year, m.Month, m.Category, m.Amount.Amount))
                .ToList(),
            readings.Count(r => r.IsFlagged),
            clock.UtcNow);
    }
}

public sealed record GetCostSummaryQuery(Guid VehicleId);

public sealed class GetCostSummaryHandler(ICurrentUser currentUser, IVehicleRepository vehicles, ICostSummaryService costs)
    : IQueryHandler<GetCostSummaryQuery, Result<CostSummaryDto>>
{
    public async Task<Result<CostSummaryDto>> HandleAsync(GetCostSummaryQuery query, CancellationToken cancellationToken = default)
    {
        var owner = currentUser.UserId;
        if (await vehicles.GetForOwnerAsync(query.VehicleId, owner, cancellationToken) is null)
        {
            return Error.NotFound("Vehicle");
        }

        return await costs.GetAsync(owner, query.VehicleId, cancellationToken);
    }
}
