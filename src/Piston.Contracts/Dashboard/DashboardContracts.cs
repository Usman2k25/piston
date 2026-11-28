using Piston.Contracts.Records;
using Piston.Contracts.Vehicles;

namespace Piston.Contracts.Dashboard;

public enum MaintenanceState
{
    Ok,
    DueSoon,
    Overdue,
    NoHistory,
}

public sealed record VehicleEconomyResponse(Guid VehicleId, string VehicleName, decimal? KmPerLitre, decimal? CostPerKm, int DistanceKm);

public sealed record MaintenanceAlertResponse(
    Guid VehicleId, string VehicleName, string Title, MaintenanceState State, int? DueAtKm, DateOnly? DueOn, int? KmLeft, int? DaysLeft);

/// <summary>The dashboard cards and charts. Money in PKR; every number calculated on the server.</summary>
public sealed record DashboardSummaryResponse(
    int Vehicles,
    int InStock,
    int Rented,
    int Sold,
    int ForSale,
    decimal SpendThisMonth,
    decimal SpendLastMonth,
    decimal RentalIncome,
    decimal RealisedProfit,
    decimal TotalInvested,
    decimal StockValueAtCost,
    int ActiveRentals,
    int BookingRequests,
    IReadOnlyList<MaintenanceAlertResponse> Maintenance,
    IReadOnlyList<MonthlySpendResponse> MonthlySpend,
    IReadOnlyList<VehicleEconomyResponse> FuelEconomy,
    DateTimeOffset GeneratedAt);

public enum RecordKind
{
    Fuel,
    Service,
    Expense,
}

public enum RecordSort
{
    Date,
    Amount,
    Vehicle,
    Kind,
    Odometer,
}

public sealed record DashboardRecordResponse(
    Guid RecordId,
    RecordKind Kind,
    Guid VehicleId,
    string VehicleName,
    DateOnly Date,
    string Title,
    string Category,
    decimal Amount,
    int? OdometerKm,
    EvidenceLevel Evidence,
    int DocumentCount);

public sealed record DashboardRecordsResponse(IReadOnlyList<DashboardRecordResponse> Items, int TotalCount, decimal TotalAmount, int Page, int PageSize);

/// <summary>Query string of GET /api/dashboard/records. Every filter is optional.</summary>
public sealed record DashboardRecordsFilter(
    DateOnly? From = null,
    DateOnly? To = null,
    Guid? VehicleId = null,
    RecordKind? Kind = null,
    string? Category = null,
    EvidenceLevel? Evidence = null,
    string? Search = null,
    RecordSort SortBy = RecordSort.Date,
    bool Descending = true,
    int Page = 1,
    int PageSize = 25);
