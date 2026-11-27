using Piston.Application.Common;
using Piston.Domain.Vehicles;

namespace Piston.Application.Vehicles;

/// <summary>The profile fields shared by create and update, so one validator checks both.</summary>
public interface IVehicleFields
{
    string Make { get; }

    string Model { get; }

    int Year { get; }

    string? Variant { get; }

    string? RegistrationNo { get; }

    FuelType FuelType { get; }

    Transmission Transmission { get; }

    string? Colour { get; }

    decimal? PurchasePrice { get; }

    DateOnly? PurchaseDate { get; }

    string? PurchasedFrom { get; }
}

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
    string? PurchasedFrom) : IVehicleFields;

/// <summary>Profile edit. The odometer is not editable here: it only moves through readings and records.</summary>
public sealed record UpdateVehicleCommand(
    Guid VehicleId,
    string Make,
    string Model,
    int Year,
    string? Variant,
    string? RegistrationNo,
    FuelType FuelType,
    Transmission Transmission,
    string? Colour,
    decimal? PurchasePrice,
    DateOnly? PurchaseDate,
    string? PurchasedFrom) : IVehicleFields;

public sealed record ChangeVehicleStatusCommand(Guid VehicleId, VehicleStatus Status);

public sealed record DeleteVehicleCommand(Guid VehicleId);

/// <summary>A new photo for the car. <see cref="Content"/> is read once, straight into storage.</summary>
public sealed record SetVehiclePhotoCommand(Guid VehicleId, string FileName, string ContentType, long SizeBytes, Stream Content);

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
    string? PhotoUrl,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    public static VehicleDto From(Vehicle v, string? photoUrl = null) => new(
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
        photoUrl,
        v.CreatedAt,
        v.UpdatedAt);
}

/// <summary>
/// Turns cars into DTOs with a signed photo URL. Photos are private files, so an &lt;img&gt; can only
/// show them through a URL signed for a limited time (one call signs every photo of a list).
/// </summary>
public sealed class VehicleDtoMapper(IFileStorage storage)
{
    public static readonly TimeSpan PhotoUrlLifetime = TimeSpan.FromHours(1);

    public async Task<VehicleDto> ToDtoAsync(Vehicle vehicle, CancellationToken cancellationToken = default) =>
        (await ToDtosAsync([vehicle], cancellationToken))[0];

    public async Task<IReadOnlyList<VehicleDto>> ToDtosAsync(IReadOnlyList<Vehicle> vehicles, CancellationToken cancellationToken = default)
    {
        var keys = vehicles.Where(v => v.PhotoKey is not null).Select(v => v.PhotoKey!).Distinct().ToList();
        var urls = keys.Count == 0
            ? new Dictionary<string, string>()
            : await storage.GetSignedUrlsAsync(keys, PhotoUrlLifetime, cancellationToken);

        return vehicles
            .Select(v => VehicleDto.From(v, v.PhotoKey is { } key && urls.TryGetValue(key, out var url) ? url : null))
            .ToList();
    }
}
