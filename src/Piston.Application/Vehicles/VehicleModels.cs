using Piston.Domain.Vehicles;

namespace Piston.Application.Vehicles;

public sealed record CreateVehicleCommand(
    string Make,
    string Model,
    int Year,
    string? Variant,
    string? RegistrationNo,
    FuelType FuelType,
    Transmission Transmission,
    string? Colour,
    int CurrentOdometerKm,
    decimal? PurchasePrice,
    DateOnly? PurchaseDate,
    string? PurchasedFrom);

public sealed record GetVehicleQuery(Guid VehicleId);

public sealed record ListVehiclesQuery;

/// <summary>What handlers return about a car. Mapped by hand from the entity (no AutoMapper).</summary>
public sealed record VehicleDto(
    Guid Id,
    string Make,
    string Model,
    int Year,
    string? Variant,
    string? RegistrationNo,
    FuelType FuelType,
    Transmission Transmission,
    string? Colour,
    int CurrentOdometerKm,
    VehicleStatus Status,
    decimal? PurchasePrice,
    DateOnly? PurchaseDate,
    string? PurchasedFrom,
    decimal? SalePrice,
    DateOnly? SaleDate,
    string? SoldTo,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    public static VehicleDto From(Vehicle v) => new(
        v.Id,
        v.Make,
        v.Model,
        v.Year,
        v.Variant,
        v.RegistrationNo,
        v.FuelType,
        v.Transmission,
        v.Colour,
        v.CurrentOdometerKm.Value,
        v.Status,
        v.PurchasePrice?.Amount,
        v.PurchaseDate,
        v.PurchasedFrom,
        v.SalePrice?.Amount,
        v.SaleDate,
        v.SoldTo,
        v.CreatedAt,
        v.UpdatedAt);
}
