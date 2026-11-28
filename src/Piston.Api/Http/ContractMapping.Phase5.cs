using Piston.Application.Dashboard;
using Piston.Application.Jobs;
using Piston.Application.Records;
using Piston.Application.Sync;
using Piston.Contracts.Dashboard;
using Piston.Contracts.Jobs;
using Piston.Contracts.Records;
using Piston.Contracts.Sync;
using Piston.Contracts.Vehicles;
using AD = Piston.Application.Dashboard;
using AR = Piston.Application.Records;
using AS = Piston.Application.Sync;
using DJ = Piston.Domain.Jobs;
using DM = Piston.Domain.Maintenance;
using DR = Piston.Domain.Records;

namespace Piston.Api.Http;

public static partial class ContractMapping
{
    // ---- Dashboard ----
    public static DashboardSummaryResponse ToResponse(this DashboardSummaryDto d) => new(
        d.Vehicles,
        d.InStock,
        d.Rented,
        d.Sold,
        d.ForSale,
        d.SpendThisMonth,
        d.SpendLastMonth,
        d.RentalIncome,
        d.RealisedProfit,
        d.TotalInvested,
        d.StockValueAtCost,
        d.ActiveRentals,
        d.BookingRequests,
        d.Maintenance.Select(m => new MaintenanceAlertResponse(
            m.VehicleId, m.VehicleName, m.Title, MapEnum<DM.MaintenanceState, MaintenanceState>(m.State), m.DueAtKm, m.DueOn, m.KmLeft, m.DaysLeft)).ToList(),
        d.MonthlySpend.Select(m => new MonthlySpendResponse(m.Year, m.Month, m.Category, m.Amount)).ToList(),
        d.FuelEconomy.Select(e => new VehicleEconomyResponse(e.VehicleId, e.VehicleName, e.KmPerLitre, e.CostPerKm, e.DistanceKm)).ToList(),
        d.GeneratedAt);

    public static GetDashboardRecordsQuery ToQuery(this DashboardRecordsFilter f) => new(
        f.From,
        f.To,
        f.VehicleId,
        f.Kind is { } k ? MapEnum<Contracts.Dashboard.RecordKind, AR.RecordKind>(k) : null,
        f.Category,
        f.Evidence is { } e ? MapEnum<EvidenceLevel, DR.EvidenceLevel>(e) : null,
        f.Search,
        MapEnum<Contracts.Dashboard.RecordSort, AD.RecordSort>(f.SortBy),
        f.Descending,
        f.Page,
        f.PageSize);

    public static DashboardRecordsResponse ToResponse(this DashboardRecordsDto d) => new(
        d.Items.Select(r => new DashboardRecordResponse(
            r.RecordId,
            MapEnum<AR.RecordKind, Contracts.Dashboard.RecordKind>(r.Kind),
            r.VehicleId,
            r.VehicleName,
            r.Date,
            r.Title,
            r.Category,
            r.Amount,
            r.OdometerKm,
            MapEnum<DR.EvidenceLevel, EvidenceLevel>(r.Evidence),
            r.DocumentCount)).ToList(),
        d.TotalCount,
        d.TotalAmount,
        d.Page,
        d.PageSize);

    // ---- Jobs ----
    public static JobResponse ToResponse(this JobDto j) => new(
        j.Id,
        MapEnum<DJ.JobType, Contracts.Jobs.JobType>(j.Type),
        MapEnum<DJ.JobStatus, Contracts.Jobs.JobStatus>(j.Status),
        j.Attempts,
        j.Error,
        j.ResultJson,
        j.CreatedAt,
        j.UpdatedAt);

    // ---- Sync ----
    public static PushSyncCommand ToCommand(this SyncPushRequest r) => new(r.Operations.Select(o => new SyncOperation(
        o.ClientOperationId,
        MapEnum<Contracts.Sync.SyncOperationKind, AS.SyncOperationKind>(o.Kind),
        o.Odometer is { } odo ? new AddOdometerReadingCommand(o.VehicleId, odo.ReadingKm, odo.Date) : null,
        o.Fuel?.ToAddCommand(o.VehicleId),
        o.Service?.ToAddCommand(o.VehicleId),
        o.Expense?.ToAddCommand(o.VehicleId))).ToList());

    public static SyncPushResponse ToResponse(this SyncPushResultDto r) => new(
        r.Results.Select(x => new SyncOperationResult(
            x.ClientOperationId, MapEnum<AS.SyncOutcome, Contracts.Sync.SyncOutcome>(x.Outcome), x.ResultId, x.Message)).ToList(),
        r.ServerTime);

    public static SyncPullResponse ToResponse(this SyncPullDto p) => new(
        p.ServerTime, p.Vehicles.Select(v => v.ToResponse()).ToList(), p.AllVehicleIds, p.Dashboard.ToResponse());
}
