using Piston.Application.Passports;
using Piston.Application.Rentals;
using Piston.Application.Reselling;
using Piston.Contracts.Documents;
using Piston.Contracts.Passports;
using Piston.Contracts.Records;
using Piston.Contracts.Rentals;
using Piston.Contracts.Reselling;
using Piston.Contracts.Vehicles;
using AP = Piston.Application.Passports;
using DD = Piston.Domain.Documents;
using DP = Piston.Domain.Passports;
using DR = Piston.Domain.Records;
using DRe = Piston.Domain.Rentals;
using DV = Piston.Domain.Vehicles;

namespace Piston.Api.Http;

// Reselling, rentals and passports (Phase 4). Same rules as the other half: by hand, enums by name.
public static partial class ContractMapping
{
    // ---- Reselling ----
    public static VehicleProfitResponse ToResponse(this VehicleProfitDto p) => new(
        p.VehicleId, p.VehicleName, MapEnum<DV.VehicleStatus, VehicleStatus>(p.Status), p.PurchasePrice, p.RunningCost,
        p.RentalIncome, p.SalePrice, p.Invested, p.Profit, p.IsRealised, p.HasPurchasePrice);

    public static PortfolioResponse ToResponse(this PortfolioDto p) => new(
        p.Vehicles, p.InStock, p.Sold, p.Rented, p.TotalInvested, p.SalesRevenue, p.RentalIncome, p.RealisedProfit,
        p.StockValueAtCost, p.Cars.Select(c => c.ToResponse()).ToList());

    // ---- Customers ----
    public static CreateCustomerCommand ToCreateCommand(this CustomerRequest r) => new(r.FullName, r.Phone, r.Cnic, r.LicenceNo, r.Notes);

    public static UpdateCustomerCommand ToUpdateCommand(this CustomerRequest r, Guid id) => new(id, r.FullName, r.Phone, r.Cnic, r.LicenceNo, r.Notes);

    public static CustomerResponse ToResponse(this CustomerDto c) => new(c.Id, c.FullName, c.Phone, c.Cnic, c.LicenceNo, c.Notes, c.CreatedAt);

    public static CustomerDetailResponse ToResponse(this CustomerDetailDto c) =>
        new(c.Customer.ToResponse(), c.Bookings.Select(b => b.ToResponse()).ToList(), c.TotalPaid, c.BalanceDue);

    // ---- Rental settings and bookings ----
    public static RentalSettingsResponse ToResponse(this RentalSettingsDto s) => new(s.VehicleId, s.DailyRate, s.Deposit, s.MinDays, s.Terms, s.IsActive);

    public static CreateBookingCommand ToCommand(this CreateBookingRequest r) =>
        new(r.VehicleId, r.CustomerId, r.StartDate, r.EndDate, r.DailyRate, r.Deposit);

    public static AddPaymentCommand ToCommand(this PaymentRequest r, Guid bookingId) => new(
        bookingId, r.Date, r.Amount, MapEnum<PaymentMethod, DRe.PaymentMethod>(r.Method), MapEnum<PaymentKind, DRe.PaymentKind>(r.Kind), r.Reference);

    public static BookingResponse ToResponse(this BookingDto b) => new(
        b.Id,
        b.VehicleId,
        b.VehicleName,
        b.RegistrationNo,
        b.CustomerId,
        b.CustomerName,
        b.CustomerPhone,
        b.StartDate,
        b.EndDate,
        b.Days,
        b.DailyRate,
        b.Deposit,
        MapEnum<DRe.BookingStatus, BookingStatus>(b.Status),
        b.OdometerOut,
        b.OdometerIn,
        b.FuelOut,
        b.FuelIn,
        b.ConditionOut,
        b.ConditionIn,
        b.ExtraCharges,
        b.TotalAmount,
        b.Income,
        b.DepositHeld,
        b.BalanceDue,
        b.Payments.Select(p => new PaymentResponse(p.Id, p.Date, p.Amount,
            MapEnum<DRe.PaymentMethod, PaymentMethod>(p.Method), MapEnum<DRe.PaymentKind, PaymentKind>(p.Kind), p.Reference)).ToList(),
        b.CreatedAt);

    public static AvailabilityResponse ToResponse(this AvailabilityDto a) => new(
        a.VehicleId, a.From, a.To,
        a.Blocked.Select(p => new BlockedPeriodResponse(p.BookingId, p.StartDate, p.EndDate, MapEnum<DRe.BookingStatus, BookingStatus>(p.Status), p.CustomerName)).ToList());

    // ---- Passports ----
    public static CreatePassportCommand ToCommand(this CreatePassportRequest r, Guid vehicleId) => new(
        vehicleId,
        (r.Sections ?? []).Select(MapEnum<PassportSection, DP.PassportSection>).ToList(),
        r.DocumentIds ?? [],
        r.ExpiresOn);

    public static PassportShareResponse ToResponse(this PassportShareDto p) => new(
        p.Id, p.VehicleId, p.VehicleName,
        p.Sections.Select(MapEnum<DP.PassportSection, PassportSection>).ToList(),
        p.DocumentIds, p.CreatedAt, p.ExpiresAt, p.RevokedAt,
        MapEnum<AP.PassportState, Contracts.Passports.PassportState>(p.State));

    public static CreatedPassportResponse ToResponse(this CreatedPassportDto c) => new(c.Share.ToResponse(), c.Token, c.Url, c.QrPngBase64);

    public static PublicPassportResponse ToResponse(this PublicPassportDto p) => new(
        p.Title,
        p.Sections.Select(MapEnum<DP.PassportSection, PassportSection>).ToList(),
        p.SharedAt,
        p.ExpiresAt,
        p.GeneratedAt,
        p.Notice,
        p.Vehicle is { } v
            ? new PassportVehicleResponse(v.Make, v.Model, v.Year, v.Variant, MapEnum<DV.FuelType, FuelType>(v.FuelType),
                MapEnum<DV.Transmission, Transmission>(v.Transmission), v.Colour, v.RegistrationNo, v.CurrentOdometerKm, v.PhotoUrl)
            : null,
        p.Odometer?.Select(r => new PassportReadingResponse(r.Date, r.Km, MapEnum<DR.OdometerSource, OdometerSource>(r.Source), r.IsFlagged)).ToList(),
        p.FuelEconomy is { } f ? new FuelEconomyResponse(f.DistanceKm, f.Litres, f.Cost, f.KmPerLitre, f.CostPerKm) : null,
        p.Services?.Select(s => new PassportServiceResponse(s.Date, s.OdometerKm, MapEnum<DR.ServiceType, ServiceType>(s.Type),
            MapEnum<DR.ServiceCategory, ServiceCategory>(s.Category), s.Title, s.Workshop, s.TotalCost, s.Parts,
            MapEnum<DR.EvidenceLevel, EvidenceLevel>(s.Evidence))).ToList(),
        p.Expenses?.Select(e => new PassportExpenseResponse(e.Date, MapEnum<DR.ExpenseCategory, ExpenseCategory>(e.Category), e.Amount,
            e.Description, MapEnum<DR.EvidenceLevel, EvidenceLevel>(e.Evidence))).ToList(),
        p.Costs is { } c
            ? new PassportCostsResponse(c.FuelCost, c.ServiceCost, c.ExpenseCost, c.TotalCost, c.DistanceKm, c.CostPerKm, c.FlaggedReadings)
            : null,
        p.Documents?.Select(d => new PassportDocumentResponse(d.Id, d.FileName, MapEnum<DD.DocumentType, DocumentType>(d.DocumentType), d.ContentType, d.Url)).ToList());
}
