using Piston.Contracts.Documents;
using Piston.Contracts.Records;
using Piston.Contracts.Vehicles;

namespace Piston.Contracts.Passports;

public enum PassportSection
{
    Profile,
    OdometerHistory,
    FuelEconomy,
    ServiceHistory,
    Expenses,
    OwnershipCosts,
    Documents,
}

public enum PassportState
{
    Active,
    Expired,
    Revoked,
}

/// <param name="ExpiresOn">Last day the link works; null = until revoked.</param>
public sealed record CreatePassportRequest(IReadOnlyList<PassportSection> Sections, IReadOnlyList<Guid>? DocumentIds = null, DateOnly? ExpiresOn = null);

public sealed record PassportShareResponse(
    Guid Id,
    Guid VehicleId,
    string VehicleName,
    IReadOnlyList<PassportSection> Sections,
    IReadOnlyList<Guid> DocumentIds,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ExpiresAt,
    DateTimeOffset? RevokedAt,
    PassportState State);

/// <summary>Only returned when the share is created: the token is not stored, so keep the link or the PDF.</summary>
public sealed record CreatedPassportResponse(PassportShareResponse Share, string Token, string Url, string QrPngBase64);

// ---- Public view (read-only, anonymous) ----

public sealed record PassportVehicleResponse(
    string Make, string Model, int Year, string? Variant, FuelType FuelType, Transmission Transmission,
    string? Colour, string? RegistrationNo, int CurrentOdometerKm, string? PhotoUrl);

public sealed record PassportReadingResponse(DateOnly Date, int Km, OdometerSource Source, bool IsFlagged);

public sealed record PassportServiceResponse(
    DateOnly Date, int OdometerKm, ServiceType Type, ServiceCategory Category, string Title, string? Workshop,
    decimal TotalCost, IReadOnlyList<string> Parts, EvidenceLevel Evidence);

public sealed record PassportExpenseResponse(DateOnly Date, ExpenseCategory Category, decimal Amount, string? Description, EvidenceLevel Evidence);

public sealed record PassportCostsResponse(
    decimal FuelCost, decimal ServiceCost, decimal ExpenseCost, decimal TotalCost, int DistanceKm, decimal? CostPerKm, int FlaggedReadings);

public sealed record PassportDocumentResponse(Guid Id, string FileName, DocumentType DocumentType, string ContentType, string? Url);

/// <summary>Sections the owner did not share are null.</summary>
public sealed record PublicPassportResponse(
    string Title,
    IReadOnlyList<PassportSection> Sections,
    DateTimeOffset SharedAt,
    DateTimeOffset? ExpiresAt,
    DateTimeOffset GeneratedAt,
    string Notice,
    PassportVehicleResponse? Vehicle,
    IReadOnlyList<PassportReadingResponse>? Odometer,
    FuelEconomyResponse? FuelEconomy,
    IReadOnlyList<PassportServiceResponse>? Services,
    IReadOnlyList<PassportExpenseResponse>? Expenses,
    PassportCostsResponse? Costs,
    IReadOnlyList<PassportDocumentResponse>? Documents);
