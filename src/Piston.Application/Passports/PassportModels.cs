using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Piston.Application.Costs;
using Piston.Domain.Documents;
using Piston.Domain.Passports;
using Piston.Domain.Records;
using Piston.Domain.Vehicles;

namespace Piston.Application.Passports;

/// <summary>
/// Passport link tokens: 32 random bytes (256 bits) written as URL-safe Base64. Only the SHA-256 hash is
/// stored, so the database alone can never be turned into working links, and the token is shown once.
/// </summary>
public static class PassportToken
{
    public const int MaxLength = 64;

    public static string New() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    public static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}

public enum PassportState
{
    Active,
    Expired,
    Revoked,
}

/// <param name="ExpiresOn">Last day the link works (Pakistan time); null = until revoked.</param>
public sealed record CreatePassportCommand(Guid VehicleId, IReadOnlyList<PassportSection> Sections, IReadOnlyList<Guid> DocumentIds, DateOnly? ExpiresOn);

public sealed record RevokePassportCommand(Guid PassportId);

/// <param name="VehicleId">Null = every car of the owner.</param>
public sealed record ListPassportsQuery(Guid? VehicleId = null);

public sealed record GetPublicPassportQuery(string Token);

public sealed record GetPublicPassportPdfQuery(string Token);

public sealed record PassportShareDto(
    Guid Id,
    Guid VehicleId,
    string VehicleName,
    IReadOnlyList<PassportSection> Sections,
    IReadOnlyList<Guid> DocumentIds,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ExpiresAt,
    DateTimeOffset? RevokedAt,
    PassportState State)
{
    public static PassportShareDto From(PassportShare p, string vehicleName, DateTimeOffset now) => new(
        p.Id,
        p.VehicleId,
        vehicleName,
        p.IncludedSections,
        p.IncludedDocumentIds,
        p.CreatedAt,
        p.ExpiresAt,
        p.RevokedAt,
        p.RevokedAt is not null ? PassportState.Revoked : p.IsActive(now) ? PassportState.Active : PassportState.Expired);
}

/// <summary>Returned once, at creation: the token is not stored, so this is the only time the link exists in clear.</summary>
public sealed record CreatedPassportDto(PassportShareDto Share, string Token, string Url, string QrPngBase64);

// ---- What a buyer sees (only the chosen sections; never purchase price, rentals, customers or the owner's identity) ----

public sealed record PassportVehicleDto(
    string Make,
    string Model,
    int Year,
    string? Variant,
    FuelType FuelType,
    Transmission Transmission,
    string? Colour,
    string? RegistrationNo,
    int CurrentOdometerKm,
    string? PhotoUrl);

public sealed record PassportReadingDto(DateOnly Date, int Km, OdometerSource Source, bool IsFlagged);

public sealed record PassportServiceDto(
    DateOnly Date,
    int OdometerKm,
    ServiceType Type,
    ServiceCategory Category,
    string Title,
    string? Workshop,
    decimal TotalCost,
    IReadOnlyList<string> Parts,
    EvidenceLevel Evidence);

public sealed record PassportExpenseDto(DateOnly Date, ExpenseCategory Category, decimal Amount, string? Description, EvidenceLevel Evidence);

public sealed record PassportCostsDto(decimal FuelCost, decimal ServiceCost, decimal ExpenseCost, decimal TotalCost, int DistanceKm, decimal? CostPerKm, int FlaggedReadings);

public sealed record PassportDocumentDto(Guid Id, string FileName, DocumentType DocumentType, string ContentType, string? Url);

public sealed record PublicPassportDto(
    string Title,
    IReadOnlyList<PassportSection> Sections,
    DateTimeOffset SharedAt,
    DateTimeOffset? ExpiresAt,
    DateTimeOffset GeneratedAt,
    string Notice,
    PassportVehicleDto? Vehicle,
    IReadOnlyList<PassportReadingDto>? Odometer,
    FuelEconomyDto? FuelEconomy,
    IReadOnlyList<PassportServiceDto>? Services,
    IReadOnlyList<PassportExpenseDto>? Expenses,
    PassportCostsDto? Costs,
    IReadOnlyList<PassportDocumentDto>? Documents)
{
    public const string OwnerSuppliedNotice =
        "All records on this passport were entered by the owner. Records marked \"document supported\" have a receipt or " +
        "invoice attached; Piston has not inspected the car or verified the records.";
}

public sealed record PassportPdfModel(PublicPassportDto Passport, string Url, byte[] QrPng);
