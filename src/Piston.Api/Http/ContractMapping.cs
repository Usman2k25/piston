using Piston.Application.Auth;
using Piston.Application.ReferenceData;
using Piston.Application.Vehicles;
using Piston.Contracts.Auth;
using Piston.Contracts.ReferenceData;
using Piston.Contracts.Vehicles;
using DV = Piston.Domain.Vehicles;

namespace Piston.Api.Http;

/// <summary>
/// Hand-written mapping between HTTP contracts and Application commands/DTOs (no AutoMapper:
/// every field move is visible and easy to explain). Enums are mapped by name.
/// </summary>
public static class ContractMapping
{
    public static RegisterCommand ToCommand(this RegisterRequest r) => new(r.Email, r.Password, r.DisplayName, r.City, r.IsReseller);

    public static LoginCommand ToCommand(this LoginRequest r) => new(r.Email, r.Password);

    public static UserResponse ToResponse(this UserProfile p) => new(p.Id, p.Email, p.DisplayName, p.City, p.IsReseller, p.Roles);

    public static AuthResponse ToResponse(this AuthTokens t) =>
        new(t.AccessToken, t.AccessTokenExpiresAt, t.RefreshToken, t.RefreshTokenExpiresAt, t.User.ToResponse());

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
        v.CreatedAt,
        v.UpdatedAt);

    public static MakeResponse ToResponse(this MakeDto m) => new(m.Id, m.Name, m.Models);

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
}
