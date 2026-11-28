using Piston.Application.Common;
using Piston.Application.Costs;
using Piston.Application.Records;
using Piston.Application.Reselling;
using Piston.Domain.Costs;
using Piston.Domain.Maintenance;
using Piston.Domain.Records;
using Piston.Domain.Rentals;
using Piston.Domain.Vehicles;

namespace Piston.Application.Dashboard;

// ---- Summary (cards + charts) ----

public sealed record GetDashboardSummaryQuery;

/// <summary>One car's fuel economy for the dashboard chart (null = not enough full-tank fills yet).</summary>
public sealed record VehicleEconomyDto(Guid VehicleId, string VehicleName, decimal? KmPerLitre, decimal? CostPerKm, int DistanceKm);

/// <summary>A confirmed schedule that needs attention (due soon, overdue, or never done).</summary>
public sealed record MaintenanceAlertDto(
    Guid VehicleId, string VehicleName, string Title, MaintenanceState State, int? DueAtKm, DateOnly? DueOn, int? KmLeft, int? DaysLeft);

/// <summary>Everything on the dashboard cards and charts. Every number is calculated in C#.</summary>
public sealed record DashboardSummaryDto(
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
    IReadOnlyList<MaintenanceAlertDto> Maintenance,
    IReadOnlyList<MonthlySpendDto> MonthlySpend,
    IReadOnlyList<VehicleEconomyDto> FuelEconomy,
    DateTimeOffset GeneratedAt);

/// <summary>
/// Builds the dashboard from what already exists: the portfolio (profit, income, stock), each car's cached
/// cost summary (monthly spend, km/L) and the confirmed maintenance schedules. Nothing is stored twice.
/// </summary>
public sealed class GetDashboardSummaryHandler(
    ICurrentUser currentUser,
    IVehicleRepository vehicles,
    IRecordRepository records,
    IRentalRepository rentals,
    IMaintenanceRepository maintenance,
    ICostSummaryService costs,
    IQueryHandler<GetPortfolioQuery, Result<PortfolioDto>> portfolio,
    IClock clock) : IQueryHandler<GetDashboardSummaryQuery, Result<DashboardSummaryDto>>
{
    /// <summary>The monthly spend chart shows this many months, ending with the current one.</summary>
    public const int ChartMonths = 6;

    public async Task<Result<DashboardSummaryDto>> HandleAsync(GetDashboardSummaryQuery q, CancellationToken cancellationToken = default)
    {
        var owner = currentUser.UserId;
        var cars = await vehicles.ListForOwnerAsync(owner, cancellationToken);
        var money = (await portfolio.HandleAsync(new GetPortfolioQuery(), cancellationToken)).Value;
        var bookings = await rentals.ListBookingsForOwnerAsync(owner, cancellationToken: cancellationToken);

        var today = clock.Today;
        var first = new DateOnly(today.Year, today.Month, 1).AddMonths(-(ChartMonths - 1));
        var spend = new List<MonthlySpendDto>();
        var economy = new List<VehicleEconomyDto>();
        foreach (var car in cars)
        {
            var summary = await costs.GetAsync(owner, car.Id, cancellationToken); // cached for 2 minutes
            spend.AddRange(summary.MonthlySpend.Where(m => new DateOnly(m.Year, m.Month, 1) >= first));
            if (summary.FuelEconomy.KmPerLitre is not null)
            {
                economy.Add(new VehicleEconomyDto(car.Id, car.DisplayName, summary.FuelEconomy.KmPerLitre, summary.FuelEconomy.CostPerKm, summary.FuelEconomy.DistanceKm));
            }
        }

        var monthly = spend
            .GroupBy(m => (m.Year, m.Month, m.Category))
            .Select(g => new MonthlySpendDto(g.Key.Year, g.Key.Month, g.Key.Category, g.Sum(m => m.Amount)))
            .OrderBy(m => m.Year).ThenBy(m => m.Month).ThenBy(m => m.Category)
            .ToList();
        var lastMonth = today.AddMonths(-1);

        return new DashboardSummaryDto(
            money.Vehicles,
            money.InStock,
            money.Rented,
            money.Sold,
            cars.Count(c => c.Status == VehicleStatus.ForSale),
            monthly.Where(m => m.Year == today.Year && m.Month == today.Month).Sum(m => m.Amount),
            monthly.Where(m => m.Year == lastMonth.Year && m.Month == lastMonth.Month).Sum(m => m.Amount),
            money.RentalIncome,
            money.RealisedProfit,
            money.TotalInvested,
            money.StockValueAtCost,
            bookings.Count(b => b.Status == BookingStatus.CheckedOut),
            bookings.Count(b => b.Status == BookingStatus.Requested),
            await MaintenanceAlertsAsync(owner, cars, today, cancellationToken),
            monthly,
            economy.OrderByDescending(e => e.KmPerLitre).ToList(),
            clock.UtcNow);
    }

    private async Task<IReadOnlyList<MaintenanceAlertDto>> MaintenanceAlertsAsync(
        Guid owner, IReadOnlyList<Vehicle> cars, DateOnly today, CancellationToken ct)
    {
        var schedules = await maintenance.ListConfirmedForOwnerAsync(owner, ct);
        var alerts = new List<MaintenanceAlertDto>();
        foreach (var car in cars.Where(c => !c.IsSold))
        {
            var mine = schedules.Where(s => s.VehicleId == car.Id).ToList();
            if (mine.Count == 0)
            {
                continue;
            }

            var services = await records.ListServicesAsync(car.Id, ct);
            foreach (var schedule in mine)
            {
                var last = services.Where(s => s.Category == schedule.Category).MaxBy(s => s.Date);
                var due = MaintenanceDue.Calculate(schedule, last?.Date, last?.OdometerKm.Value, car.CurrentOdometerKm.Value, today);
                if (due.NeedsAttention)
                {
                    alerts.Add(new MaintenanceAlertDto(car.Id, car.DisplayName, schedule.Title, due.State, due.DueAtKm, due.DueOn, due.KmLeft, due.DaysLeft));
                }
            }
        }

        return alerts.OrderByDescending(a => a.State == MaintenanceState.Overdue).ThenBy(a => a.DaysLeft ?? int.MaxValue).ToList();
    }
}

// ---- Records table (filter, sort, page) ----

public enum RecordSort
{
    Date,
    Amount,
    Vehicle,
    Kind,
    Odometer,
}

/// <summary>Every filter of the dashboard records table. All are optional.</summary>
/// <param name="Category">Service category (Oil, Brakes, …), expense category (Insurance, …) or "Fuel".</param>
public sealed record GetDashboardRecordsQuery(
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

/// <summary>One money record (fuel, service, expense) of any of the owner's cars.</summary>
public sealed record DashboardRecordDto(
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

/// <param name="TotalCount">Rows matching the filters (all pages).</param>
/// <param name="TotalAmount">Sum of <see cref="DashboardRecordDto.Amount"/> over all matching rows.</param>
public sealed record DashboardRecordsDto(IReadOnlyList<DashboardRecordDto> Items, int TotalCount, decimal TotalAmount, int Page, int PageSize);

/// <summary>Turns a car's records into table rows and applies the filters. Pure functions: unit-tested directly.</summary>
public static class RecordTable
{
    public const int MaxPageSize = 100;

    public static IEnumerable<DashboardRecordDto> Rows(
        Vehicle car, IEnumerable<FuelEntry> fuel, IEnumerable<ServiceRecord> services, IEnumerable<Expense> expenses, IReadOnlyDictionary<Guid, int> documents)
    {
        EvidenceLevel Evidence(Guid id) => documents.GetValueOrDefault(id) > 0 ? EvidenceLevel.DocumentSupported : EvidenceLevel.OwnerEntered;

        foreach (var f in fuel)
        {
            yield return new(f.Id, RecordKind.Fuel, car.Id, car.DisplayName, f.Date, f.Station is null ? "Fuel" : "Fuel · " + f.Station,
                "Fuel", f.TotalPrice.Amount, f.OdometerKm.Value, Evidence(f.Id), documents.GetValueOrDefault(f.Id));
        }

        foreach (var s in services)
        {
            yield return new(s.Id, RecordKind.Service, car.Id, car.DisplayName, s.Date, s.Title,
                s.Category.ToString(), s.TotalCost.Amount, s.OdometerKm.Value, Evidence(s.Id), documents.GetValueOrDefault(s.Id));
        }

        foreach (var e in expenses)
        {
            yield return new(e.Id, RecordKind.Expense, car.Id, car.DisplayName, e.Date, e.Description ?? e.Category.ToString(),
                e.Category.ToString(), e.Amount.Amount, null, Evidence(e.Id), documents.GetValueOrDefault(e.Id));
        }
    }

    public static DashboardRecordsDto Apply(IEnumerable<DashboardRecordDto> rows, GetDashboardRecordsQuery q)
    {
        var filtered = rows.Where(r =>
            (q.From is null || r.Date >= q.From) &&
            (q.To is null || r.Date <= q.To) &&
            (q.VehicleId is null || r.VehicleId == q.VehicleId) &&
            (q.Kind is null || r.Kind == q.Kind) &&
            (string.IsNullOrWhiteSpace(q.Category) || string.Equals(r.Category, q.Category, StringComparison.OrdinalIgnoreCase)) &&
            (q.Evidence is null || r.Evidence == q.Evidence) &&
            (string.IsNullOrWhiteSpace(q.Search) ||
             r.Title.Contains(q.Search, StringComparison.OrdinalIgnoreCase) ||
             r.VehicleName.Contains(q.Search, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        IOrderedEnumerable<DashboardRecordDto> sorted = (q.SortBy, q.Descending) switch
        {
            (RecordSort.Amount, true) => filtered.OrderByDescending(r => r.Amount),
            (RecordSort.Amount, false) => filtered.OrderBy(r => r.Amount),
            (RecordSort.Vehicle, true) => filtered.OrderByDescending(r => r.VehicleName),
            (RecordSort.Vehicle, false) => filtered.OrderBy(r => r.VehicleName),
            (RecordSort.Kind, true) => filtered.OrderByDescending(r => r.Kind),
            (RecordSort.Kind, false) => filtered.OrderBy(r => r.Kind),
            (RecordSort.Odometer, true) => filtered.OrderByDescending(r => r.OdometerKm ?? -1),
            (RecordSort.Odometer, false) => filtered.OrderBy(r => r.OdometerKm ?? int.MaxValue),
            (_, true) => filtered.OrderByDescending(r => r.Date),
            (_, false) => filtered.OrderBy(r => r.Date),
        };

        var size = Math.Clamp(q.PageSize, 1, MaxPageSize);
        var page = Math.Max(1, q.Page);
        var items = sorted.ThenByDescending(r => r.Date).ThenBy(r => r.RecordId).Skip((page - 1) * size).Take(size).ToList();
        return new DashboardRecordsDto(items, filtered.Count, filtered.Sum(r => r.Amount), page, size);
    }
}

/// <summary>
/// Loads the records of the owner's cars (or one car) and filters them in memory. An owner has a handful of
/// cars and a few hundred records, so this stays fast and keeps the filter logic in testable C#; a large
/// dealer would move the filters into the SQL query instead.
/// </summary>
public sealed class GetDashboardRecordsHandler(
    ICurrentUser currentUser,
    IVehicleRepository vehicles,
    IRecordRepository records,
    IDocumentRepository documents) : IQueryHandler<GetDashboardRecordsQuery, Result<DashboardRecordsDto>>
{
    public async Task<Result<DashboardRecordsDto>> HandleAsync(GetDashboardRecordsQuery q, CancellationToken cancellationToken = default)
    {
        if (q.From is { } from && q.To is { } to && to < from)
        {
            return Error.Validation("The end date must be on or after the start date.");
        }

        var cars = await vehicles.ListForOwnerAsync(currentUser.UserId, cancellationToken);
        if (q.VehicleId is { } only)
        {
            cars = cars.Where(c => c.Id == only).ToList();
        }

        var rows = new List<DashboardRecordDto>();
        foreach (var car in cars)
        {
            var counts = await documents.CountByRecordAsync(car.Id, cancellationToken);
            rows.AddRange(RecordTable.Rows(
                car,
                q.Kind is null or RecordKind.Fuel ? await records.ListFuelAsync(car.Id, cancellationToken) : [],
                q.Kind is null or RecordKind.Service ? await records.ListServicesAsync(car.Id, cancellationToken) : [],
                q.Kind is null or RecordKind.Expense ? await records.ListExpensesAsync(car.Id, cancellationToken) : [],
                counts));
        }

        return RecordTable.Apply(rows, q);
    }
}
