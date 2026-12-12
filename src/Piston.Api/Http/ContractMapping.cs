using Piston.Application.Auth;
using Piston.Application.Costs;
using Piston.Application.Documents;
using Piston.Application.Records;
using Piston.Application.ReferenceData;
using TimelineEntryDto = Piston.Application.Timeline.TimelineEntryDto;
using Piston.Application.Vehicles;
using Piston.Contracts.Auth;
using Piston.Contracts.Documents;
using Piston.Contracts.Records;
using Piston.Contracts.ReferenceData;
using Piston.Contracts.Vehicles;
using DD = Piston.Domain.Documents;
using DR = Piston.Domain.Records;
using DT = Piston.Application.Timeline;
using DV = Piston.Domain.Vehicles;

namespace Piston.Api.Http;

/// <summary>
/// Hand-written mapping between HTTP contracts and Application commands/DTOs (no AutoMapper:
/// every field move is visible and easy to explain). Enums are mapped by name.
/// </summary>
public static partial class ContractMapping
{
    // ---- Auth ----
    public static RegisterCommand ToCommand(this RegisterRequest r) => new(r.Email, r.Password, r.DisplayName, r.City, r.IsReseller, r.Phone, r.Cnic, r.LicenceNo, r.AccountType);

    public static LoginCommand ToCommand(this LoginRequest r) => new(r.Email, r.Password);

    public static UserResponse ToResponse(this UserProfile p) => new(p.Id, p.Email, p.DisplayName, p.City, p.IsReseller, p.Roles, p.Phone, p.Cnic, p.LicenceNo);

    public static AuthResponse ToResponse(this AuthTokens t) =>
        new(t.AccessToken, t.AccessTokenExpiresAt, t.RefreshToken, t.RefreshTokenExpiresAt, t.User.ToResponse());

    // ---- Vehicles ----
    public static CreateVehicleCommand ToCommand(this CreateVehicleRequest r) => new(
        r.Make,
        r.Model,
        r.Year,
        r.Variant,
        r.RegistrationNo,
        MapEnum<FuelType, DV.FuelType>(r.FuelType),
        MapEnum<Transmission, DV.Transmission>(r.Transmission),
        r.Colour,
        r.CurrentOdometerKm,
        r.PurchasePrice,
        r.PurchaseDate,
        r.PurchasedFrom);

    public static UpdateVehicleCommand ToCommand(this UpdateVehicleRequest r, Guid vehicleId) => new(
        vehicleId,
        r.Make,
        r.Model,
        r.Year,
        r.Variant,
        r.RegistrationNo,
        MapEnum<FuelType, DV.FuelType>(r.FuelType),
        MapEnum<Transmission, DV.Transmission>(r.Transmission),
        r.Colour,
        r.PurchasePrice,
        r.PurchaseDate,
        r.PurchasedFrom);

    public static VehicleResponse ToResponse(this VehicleDto v) => new(
        v.Id,
        v.Make,
        v.Model,
        v.Year,
        v.Variant,
        v.RegistrationNo,
        MapEnum<DV.FuelType, FuelType>(v.FuelType),
        MapEnum<DV.Transmission, Transmission>(v.Transmission),
        v.Colour,
        v.CurrentOdometerKm,
        MapEnum<DV.VehicleStatus, VehicleStatus>(v.Status),
        v.PurchasePrice,
        v.PurchaseDate,
        v.PurchasedFrom,
        v.SalePrice,
        v.SaleDate,
        v.SoldTo,
        v.PhotoUrl,
        v.CreatedAt,
        v.UpdatedAt);

    public static MakeResponse ToResponse(this MakeDto m) => new(m.Id, m.Name, m.Models);

    // ---- Records ----
    public static OdometerReadingResponse ToResponse(this OdometerReadingDto r) =>
        new(r.Id, r.ReadingKm, r.RecordedAt, MapEnum<DR.OdometerSource, OdometerSource>(r.Source), r.IsFlagged);

    public static AddFuelEntryCommand ToAddCommand(this FuelEntryRequest r, Guid vehicleId) =>
        new(vehicleId, r.Date, r.OdometerKm, r.Litres, r.TotalPrice, r.IsFullTank, r.Station);

    public static UpdateFuelEntryCommand ToUpdateCommand(this FuelEntryRequest r, Guid recordId) =>
        new(recordId, r.Date, r.OdometerKm, r.Litres, r.TotalPrice, r.IsFullTank, r.Station);

    public static FuelEntryResponse ToResponse(this FuelEntryDto f) =>
        new(f.Id, f.VehicleId, f.Date, f.OdometerKm, f.Litres, f.TotalPrice, f.PricePerLitre, f.IsFullTank, f.Station, f.DocumentCount);

    public static AddServiceRecordCommand ToAddCommand(this ServiceRecordRequest r, Guid vehicleId) => new(
        vehicleId, r.Date, r.OdometerKm,
        MapEnum<ServiceType, DR.ServiceType>(r.Type), MapEnum<ServiceCategory, DR.ServiceCategory>(r.Category),
        r.Title, r.Description, r.Workshop, r.LabourCost, ToItems(r.Items));

    public static UpdateServiceRecordCommand ToUpdateCommand(this ServiceRecordRequest r, Guid recordId) => new(
        recordId, r.Date, r.OdometerKm,
        MapEnum<ServiceType, DR.ServiceType>(r.Type), MapEnum<ServiceCategory, DR.ServiceCategory>(r.Category),
        r.Title, r.Description, r.Workshop, r.LabourCost, ToItems(r.Items));

    public static ServiceRecordResponse ToResponse(this ServiceRecordDto s) => new(
        s.Id,
        s.VehicleId,
        s.Date,
        s.OdometerKm,
        MapEnum<DR.ServiceType, ServiceType>(s.Type),
        MapEnum<DR.ServiceCategory, ServiceCategory>(s.Category),
        s.Title,
        s.Description,
        s.Workshop,
        s.LabourCost,
        s.PartsCost,
        s.TotalCost,
        s.Items.Select(i => new ServiceItemResponse(i.Id, i.PartName, i.Brand, i.Quantity, i.UnitCost, i.Total)).ToList(),
        s.DocumentCount);

    public static AddExpenseCommand ToAddCommand(this ExpenseRequest r, Guid vehicleId) =>
        new(vehicleId, r.Date, MapEnum<ExpenseCategory, DR.ExpenseCategory>(r.Category), r.Amount, r.Description);

    public static UpdateExpenseCommand ToUpdateCommand(this ExpenseRequest r, Guid recordId) =>
        new(recordId, r.Date, MapEnum<ExpenseCategory, DR.ExpenseCategory>(r.Category), r.Amount, r.Description);

    public static ExpenseResponse ToResponse(this ExpenseDto e) =>
        new(e.Id, e.VehicleId, e.Date, MapEnum<DR.ExpenseCategory, ExpenseCategory>(e.Category), e.Amount, e.Description, e.DocumentCount);

    // ---- Documents, timeline, costs ----
    public static DocumentResponse ToResponse(this DocumentDto d) => new(
        d.Id,
        d.VehicleId,
        d.FileName,
        d.ContentType,
        d.SizeBytes,
        MapEnum<DD.DocumentType, DocumentType>(d.DocumentType),
        d.LinkedRecordType is { } t ? MapEnum<DD.LinkedRecordType, LinkedRecordType>(t) : null,
        d.LinkedRecordId,
        d.UploadedAt);

    public static TimelineEntryResponse ToResponse(this TimelineEntryDto e) => new(
        e.Date,
        MapEnum<DT.TimelineEntryKind, TimelineEntryKind>(e.Kind),
        e.RecordId,
        e.Title,
        e.Detail,
        e.Amount,
        e.OdometerKm,
        MapEnum<DR.EvidenceLevel, EvidenceLevel>(e.Evidence),
        e.IsFlagged,
        e.DocumentCount);

    public static CostSummaryResponse ToResponse(this CostSummaryDto c) => new(
        c.VehicleId,
        c.FuelCost,
        c.ServiceCost,
        c.ExpenseCost,
        c.TotalCost,
        c.DistanceKm,
        c.CostPerKm,
        new FuelEconomyResponse(c.FuelEconomy.DistanceKm, c.FuelEconomy.Litres, c.FuelEconomy.Cost, c.FuelEconomy.KmPerLitre, c.FuelEconomy.CostPerKm),
        c.MonthlySpend.Select(m => new MonthlySpendResponse(m.Year, m.Month, m.Category, m.Amount)).ToList(),
        c.FlaggedReadings,
        c.CalculatedAt);

    /// <summary>
    /// Maps an enum to the same-named member of another enum. An unknown value (e.g. 99 sent as a number)
    /// is passed through as an undefined value, which the validator's IsInEnum rule then rejects.
    /// </summary>
    public static TTo MapEnum<TFrom, TTo>(TFrom value)
        where TFrom : struct, Enum
        where TTo : struct, Enum =>
        Enum.TryParse<TTo>(value.ToString(), out var mapped) && Enum.IsDefined(mapped)
            ? mapped
            : (TTo)Enum.ToObject(typeof(TTo), -1);

    private static IReadOnlyList<ServiceItemInput> ToItems(IReadOnlyList<ServiceItemRequest>? items) =>
        (items ?? []).Select(i => new ServiceItemInput(i.PartName, i.Brand, i.Quantity, i.UnitCost)).ToList();
}
