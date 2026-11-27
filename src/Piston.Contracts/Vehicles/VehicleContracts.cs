namespace Piston.Contracts.Vehicles;

// Contracts keep their own copies of the enums: clients never reference the Domain.
// They travel as text ("Petrol"), so the names must match the Domain enums.

public enum FuelType
{
    Petrol,
    Diesel,
    Hybrid,
    Electric,
    Cng,
}

public enum Transmission
{
    Manual,
    Automatic,
}

public enum VehicleStatus
{
    Owned,
    InPreparation,
    ForSale,
    AvailableForRent,
    Rented,
    Sold,
}

public sealed record CreateVehicleRequest(
    string Make,
    string Model,
    int Year,
    string? Variant,
    string? RegistrationNo,
    FuelType FuelType,
    Transmission Transmission,
    string? Colour,
    int CurrentOdometerKm,
    decimal? PurchasePrice = null,
    DateOnly? PurchaseDate = null,
    string? PurchasedFrom = null);

public sealed record VehicleResponse(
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
    string? PhotoUrl,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <summary>Profile edit. The odometer is changed through readings, fuel and service records.</summary>
public sealed record UpdateVehicleRequest(
    string Make,
    string Model,
    int Year,
    string? Variant,
    string? RegistrationNo,
    FuelType FuelType,
    Transmission Transmission,
    string? Colour,
    decimal? PurchasePrice = null,
    DateOnly? PurchaseDate = null,
    string? PurchasedFrom = null);

public sealed record ChangeVehicleStatusRequest(VehicleStatus Status);
