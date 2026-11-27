namespace Piston.Contracts.Records;

// Copies of the Domain enums (same names; they travel as text).

public enum OdometerSource
{
    Manual,
    Fuel,
    Service,
    RentalOut,
    RentalReturn,
}

public enum ServiceType
{
    Maintenance,
    Repair,
    Modification,
    Inspection,
}

public enum ServiceCategory
{
    Engine,
    Oil,
    Transmission,
    Brakes,
    Suspension,
    Steering,
    Electrical,
    AirConditioning,
    Cooling,
    Tyres,
    Body,
    Interior,
    Other,
}

public enum ExpenseCategory
{
    Insurance,
    Registration,
    Tyres,
    Washing,
    Parking,
    Tolls,
    Other,
}

public enum EvidenceLevel
{
    OwnerEntered,
    DocumentSupported,
}

/// <param name="Date">Day of the reading; omit for "now".</param>
public sealed record AddOdometerReadingRequest(int ReadingKm, DateOnly? Date = null);

public sealed record OdometerReadingResponse(Guid Id, int ReadingKm, DateTimeOffset RecordedAt, OdometerSource Source, bool IsFlagged);

/// <summary>Used for both adding (POST) and editing (PUT) a fuel fill.</summary>
public sealed record FuelEntryRequest(DateOnly Date, int OdometerKm, decimal Litres, decimal TotalPrice, bool IsFullTank, string? Station = null);

public sealed record FuelEntryResponse(
    Guid Id,
    Guid VehicleId,
    DateOnly Date,
    int OdometerKm,
    decimal Litres,
    decimal TotalPrice,
    decimal PricePerLitre,
    bool IsFullTank,
    string? Station,
    int DocumentCount);

public sealed record ServiceItemRequest(string PartName, string? Brand, decimal Quantity, decimal UnitCost);

/// <summary>Used for both add and edit; on edit, <see cref="Items"/> replaces every part line.</summary>
public sealed record ServiceRecordRequest(
    DateOnly Date,
    int OdometerKm,
    ServiceType Type,
    ServiceCategory Category,
    string Title,
    string? Description,
    string? Workshop,
    decimal LabourCost,
    IReadOnlyList<ServiceItemRequest> Items);

public sealed record ServiceItemResponse(Guid Id, string PartName, string? Brand, decimal Quantity, decimal UnitCost, decimal Total);

public sealed record ServiceRecordResponse(
    Guid Id,
    Guid VehicleId,
    DateOnly Date,
    int OdometerKm,
    ServiceType Type,
    ServiceCategory Category,
    string Title,
    string? Description,
    string? Workshop,
    decimal LabourCost,
    decimal PartsCost,
    decimal TotalCost,
    IReadOnlyList<ServiceItemResponse> Items,
    int DocumentCount);

public sealed record ExpenseRequest(DateOnly Date, ExpenseCategory Category, decimal Amount, string? Description = null);

public sealed record ExpenseResponse(Guid Id, Guid VehicleId, DateOnly Date, ExpenseCategory Category, decimal Amount, string? Description, int DocumentCount);
