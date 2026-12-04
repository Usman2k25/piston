using Piston.Domain.Records;

namespace Piston.Application.Records;

// ---- Odometer ----

/// <param name="Date">Day of the reading; null = now.</param>
public sealed record AddOdometerReadingCommand(Guid VehicleId, int ReadingKm, DateOnly? Date);

/// <param name="Date">New day of the reading; null = keep the current moment.</param>
public sealed record UpdateOdometerReadingCommand(Guid ReadingId, int ReadingKm, DateOnly? Date);

public sealed record DeleteOdometerReadingCommand(Guid ReadingId);

public sealed record ListOdometerQuery(Guid VehicleId);

public sealed record OdometerReadingDto(Guid Id, int ReadingKm, DateTimeOffset RecordedAt, OdometerSource Source, bool IsFlagged)
{
    public static OdometerReadingDto From(OdometerReading r) => new(r.Id, r.ReadingKm.Value, r.RecordedAt, r.Source, r.IsFlagged);
}

// ---- Fuel ----

/// <summary>Fields shared by add and edit, so one validator checks both.</summary>
public interface IFuelFields
{
    DateOnly Date { get; }

    int OdometerKm { get; }

    decimal Litres { get; }

    decimal TotalPrice { get; }

    bool IsFullTank { get; }

    string? Station { get; }
}

public sealed record AddFuelEntryCommand(
    Guid VehicleId, DateOnly Date, int OdometerKm, decimal Litres, decimal TotalPrice, bool IsFullTank, string? Station) : IFuelFields;

public sealed record UpdateFuelEntryCommand(
    Guid RecordId, DateOnly Date, int OdometerKm, decimal Litres, decimal TotalPrice, bool IsFullTank, string? Station) : IFuelFields;

public sealed record ListFuelQuery(Guid VehicleId);

public sealed record FuelEntryDto(
    Guid Id,
    Guid VehicleId,
    DateOnly Date,
    int OdometerKm,
    decimal Litres,
    decimal TotalPrice,
    decimal PricePerLitre,
    bool IsFullTank,
    string? Station,
    int DocumentCount)
{
    public static FuelEntryDto From(FuelEntry f, int documents = 0) =>
        new(f.Id, f.VehicleId, f.Date, f.OdometerKm.Value, f.Litres, f.TotalPrice.Amount, f.PricePerLitre, f.IsFullTank, f.Station, documents);
}

// ---- Services (maintenance, repair, modification, inspection) ----

public sealed record ServiceItemInput(string PartName, string? Brand, decimal Quantity, decimal UnitCost);

public interface IServiceFields
{
    DateOnly Date { get; }

    int OdometerKm { get; }

    ServiceType Type { get; }

    ServiceCategory Category { get; }

    string Title { get; }

    string? Description { get; }

    string? Workshop { get; }

    decimal LabourCost { get; }

    IReadOnlyList<ServiceItemInput> Items { get; }
}

public sealed record AddServiceRecordCommand(
    Guid VehicleId,
    DateOnly Date,
    int OdometerKm,
    ServiceType Type,
    ServiceCategory Category,
    string Title,
    string? Description,
    string? Workshop,
    decimal LabourCost,
    IReadOnlyList<ServiceItemInput> Items) : IServiceFields;

/// <summary>Edit replaces the whole list of part lines with <see cref="Items"/>.</summary>
public sealed record UpdateServiceRecordCommand(
    Guid RecordId,
    DateOnly Date,
    int OdometerKm,
    ServiceType Type,
    ServiceCategory Category,
    string Title,
    string? Description,
    string? Workshop,
    decimal LabourCost,
    IReadOnlyList<ServiceItemInput> Items) : IServiceFields;

public sealed record ListServicesQuery(Guid VehicleId);

public sealed record ServiceItemDto(Guid Id, string PartName, string? Brand, decimal Quantity, decimal UnitCost, decimal Total);

public sealed record ServiceRecordDto(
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
    IReadOnlyList<ServiceItemDto> Items,
    int DocumentCount)
{
    public static ServiceRecordDto From(ServiceRecord s, int documents = 0) => new(
        s.Id,
        s.VehicleId,
        s.Date,
        s.OdometerKm.Value,
        s.Type,
        s.Category,
        s.Title,
        s.Description,
        s.Workshop,
        s.LabourCost.Amount,
        s.PartsCost.Amount,
        s.TotalCost.Amount,
        s.Items.Select(i => new ServiceItemDto(i.Id, i.PartName, i.Brand, i.Quantity, i.UnitCost.Amount, i.Total.Amount)).ToList(),
        documents);
}

// ---- Expenses ----

public interface IExpenseFields
{
    DateOnly Date { get; }

    ExpenseCategory Category { get; }

    decimal Amount { get; }

    string? Description { get; }
}

public sealed record AddExpenseCommand(Guid VehicleId, DateOnly Date, ExpenseCategory Category, decimal Amount, string? Description) : IExpenseFields;

public sealed record UpdateExpenseCommand(Guid RecordId, DateOnly Date, ExpenseCategory Category, decimal Amount, string? Description) : IExpenseFields;

public sealed record ListExpensesQuery(Guid VehicleId);

public sealed record ExpenseDto(Guid Id, Guid VehicleId, DateOnly Date, ExpenseCategory Category, decimal Amount, string? Description, int DocumentCount)
{
    public static ExpenseDto From(Expense e, int documents = 0) =>
        new(e.Id, e.VehicleId, e.Date, e.Category, e.Amount.Amount, e.Description, documents);
}

// ---- Delete (any record kind) ----

/// <summary>Kind of record to delete. Documents attached to it stay on the car, unattached.</summary>
public enum RecordKind
{
    Fuel,
    Service,
    Expense,
}

public sealed record DeleteRecordCommand(RecordKind Kind, Guid RecordId);
