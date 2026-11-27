using Piston.Contracts.Vehicles;

namespace Piston.Contracts.Reselling;

public sealed record RecordSaleRequest(decimal SalePrice, DateOnly SaleDate, string? SoldTo = null);

/// <summary>Profit = sale price + rental income − (purchase price + running costs). Realised once sold.</summary>
public sealed record VehicleProfitResponse(
    Guid VehicleId,
    string VehicleName,
    VehicleStatus Status,
    decimal? PurchasePrice,
    decimal RunningCost,
    decimal RentalIncome,
    decimal? SalePrice,
    decimal Invested,
    decimal Profit,
    bool IsRealised,
    bool HasPurchasePrice);

public sealed record PortfolioResponse(
    int Vehicles,
    int InStock,
    int Sold,
    int Rented,
    decimal TotalInvested,
    decimal SalesRevenue,
    decimal RentalIncome,
    decimal RealisedProfit,
    decimal StockValueAtCost,
    IReadOnlyList<VehicleProfitResponse> Cars);
