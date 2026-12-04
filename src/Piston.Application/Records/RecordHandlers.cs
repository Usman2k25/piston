using FluentValidation;
using Piston.Application.Common;
using Piston.Domain.Common;
using Piston.Domain.Documents;
using Piston.Domain.Records;

namespace Piston.Application.Records;

// One handler per use case. The shared steps (ownership, sold check, odometer, audit, save,
// cache invalidation) are in VehicleRecordWriter; each handler only builds or changes its record.

public sealed class AddOdometerReadingHandler(IValidator<AddOdometerReadingCommand> validator, VehicleRecordWriter writer)
    : ICommandHandler<AddOdometerReadingCommand, Result<OdometerReadingDto>>
{
    public async Task<Result<OdometerReadingDto>> HandleAsync(AddOdometerReadingCommand command, CancellationToken cancellationToken = default)
    {
        if (await validator.ValidateToErrorAsync(command, cancellationToken) is { } error)
        {
            return error;
        }

        var vehicle = await writer.LoadEditableAsync(command.VehicleId, cancellationToken);
        if (vehicle is null)
        {
            return Error.NotFound("Vehicle");
        }

        var reading = await writer.RecordOdometerAsync(vehicle, command.ReadingKm, command.Date, OdometerSource.Manual, cancellationToken);
        await writer.SaveAsync(vehicle, nameof(OdometerReading), reading.Id, reading.IsFlagged ? "CreatedFlagged" : "Created", cancellationToken);
        return OdometerReadingDto.From(reading);
    }
}

/// <summary>
/// Fixes a typo in a manual reading. Readings made by a fuel fill, service or rental belong to that record,
/// so they change only when the record does (409 here). The whole history is re-flagged afterwards.
/// </summary>
public sealed class UpdateOdometerReadingHandler(
    IValidator<UpdateOdometerReadingCommand> validator, VehicleRecordWriter writer, IRecordRepository records, IClock clock)
    : ICommandHandler<UpdateOdometerReadingCommand, Result<OdometerReadingDto>>
{
    public async Task<Result<OdometerReadingDto>> HandleAsync(UpdateOdometerReadingCommand c, CancellationToken cancellationToken = default)
    {
        if (await validator.ValidateToErrorAsync(c, cancellationToken) is { } error)
        {
            return error;
        }

        var reading = await records.GetOdometerAsync(c.ReadingId, cancellationToken);
        var vehicle = reading is null ? null : await writer.LoadEditableAsync(reading.VehicleId, cancellationToken);
        if (reading is null || vehicle is null)
        {
            return Error.NotFound("Odometer reading");
        }

        if (reading.Source != OdometerSource.Manual)
        {
            return OdometerRules.LinkedReading;
        }

        var history = await records.ListOdometerForUpdateAsync(vehicle.Id, cancellationToken);
        var at = c.Date is { } day && day != RecordTime.ToPakistanDate(reading.RecordedAt)
            ? RecordTime.ToTimestamp(day, clock)
            : reading.RecordedAt;
        reading.Correct(Kilometres.Of(c.ReadingKm), at, clock.UtcNow);
        writer.Reflag(vehicle, history);
        await writer.SaveAsync(vehicle, nameof(OdometerReading), reading.Id, "Updated", cancellationToken);
        return OdometerReadingDto.From(reading);
    }
}

/// <summary>Deletes a manual reading (e.g. entered twice), then re-flags the rest and re-computes the car's odometer.</summary>
public sealed class DeleteOdometerReadingHandler(VehicleRecordWriter writer, IRecordRepository records)
    : ICommandHandler<DeleteOdometerReadingCommand, Result>
{
    public async Task<Result> HandleAsync(DeleteOdometerReadingCommand c, CancellationToken cancellationToken = default)
    {
        var reading = await records.GetOdometerAsync(c.ReadingId, cancellationToken);
        var vehicle = reading is null ? null : await writer.LoadEditableAsync(reading.VehicleId, cancellationToken);
        if (reading is null || vehicle is null)
        {
            return Result.Failure(Error.NotFound("Odometer reading"));
        }

        if (reading.Source != OdometerSource.Manual)
        {
            return Result.Failure(OdometerRules.LinkedReading);
        }

        var history = await records.ListOdometerForUpdateAsync(vehicle.Id, cancellationToken);
        records.Remove(reading);
        writer.Reflag(vehicle, history.Where(r => r.Id != reading.Id));
        await writer.SaveAsync(vehicle, nameof(OdometerReading), reading.Id, "Deleted", cancellationToken);
        return Result.Success();
    }
}

internal static class OdometerRules
{
    public static readonly Error LinkedReading = Error.Conflict(
        "linked_reading", "This reading belongs to a fuel, service or rental record. Edit that record instead.");
}

public sealed class AddFuelEntryHandler(IValidator<AddFuelEntryCommand> validator, VehicleRecordWriter writer, IRecordRepository records)
    : ICommandHandler<AddFuelEntryCommand, Result<FuelEntryDto>>
{
    public async Task<Result<FuelEntryDto>> HandleAsync(AddFuelEntryCommand c, CancellationToken cancellationToken = default)
    {
        if (await validator.ValidateToErrorAsync(c, cancellationToken) is { } error)
        {
            return error;
        }

        var vehicle = await writer.LoadEditableAsync(c.VehicleId, cancellationToken);
        if (vehicle is null)
        {
            return Error.NotFound("Vehicle");
        }

        var entry = new FuelEntry(vehicle.Id, c.Date, Kilometres.Of(c.OdometerKm), c.Litres, Money.Of(c.TotalPrice), c.IsFullTank, c.Station);
        records.Add(entry);
        await writer.RecordOdometerAsync(vehicle, c.OdometerKm, c.Date, OdometerSource.Fuel, cancellationToken);
        await writer.SaveAsync(vehicle, nameof(FuelEntry), entry.Id, "Created", cancellationToken);
        return FuelEntryDto.From(entry);
    }
}

public sealed class UpdateFuelEntryHandler(IValidator<UpdateFuelEntryCommand> validator, VehicleRecordWriter writer, IRecordRepository records)
    : ICommandHandler<UpdateFuelEntryCommand, Result<FuelEntryDto>>
{
    public async Task<Result<FuelEntryDto>> HandleAsync(UpdateFuelEntryCommand c, CancellationToken cancellationToken = default)
    {
        if (await validator.ValidateToErrorAsync(c, cancellationToken) is { } error)
        {
            return error;
        }

        var entry = await records.GetFuelAsync(c.RecordId, cancellationToken);
        var vehicle = entry is null ? null : await writer.LoadEditableAsync(entry.VehicleId, cancellationToken);
        if (entry is null || vehicle is null)
        {
            return Error.NotFound("Fuel entry");
        }

        var (oldDate, oldKm) = (entry.Date, entry.OdometerKm);
        entry.Update(c.Date, Kilometres.Of(c.OdometerKm), c.Litres, Money.Of(c.TotalPrice), c.IsFullTank, c.Station, writer.Now);
        if (!await writer.MoveLinkedReadingAsync(vehicle, OdometerSource.Fuel, oldDate, oldKm, entry.Date, entry.OdometerKm, cancellationToken))
        {
            vehicle.ApplyOdometer(entry.OdometerKm, writer.Now);
        }
        await writer.SaveAsync(vehicle, nameof(FuelEntry), entry.Id, "Updated", cancellationToken);
        return FuelEntryDto.From(entry);
    }
}

public sealed class AddServiceRecordHandler(IValidator<AddServiceRecordCommand> validator, VehicleRecordWriter writer, IRecordRepository records)
    : ICommandHandler<AddServiceRecordCommand, Result<ServiceRecordDto>>
{
    public async Task<Result<ServiceRecordDto>> HandleAsync(AddServiceRecordCommand c, CancellationToken cancellationToken = default)
    {
        if (await validator.ValidateToErrorAsync(c, cancellationToken) is { } error)
        {
            return error;
        }

        var vehicle = await writer.LoadEditableAsync(c.VehicleId, cancellationToken);
        if (vehicle is null)
        {
            return Error.NotFound("Vehicle");
        }

        var record = new ServiceRecord(vehicle.Id, c.Date, Kilometres.Of(c.OdometerKm), c.Type, c.Category, c.Title,
            Money.Of(c.LabourCost), c.Description, c.Workshop);
        foreach (var item in c.Items)
        {
            record.AddItem(item.PartName, item.Quantity, Money.Of(item.UnitCost), item.Brand);
        }

        records.Add(record);
        await writer.RecordOdometerAsync(vehicle, c.OdometerKm, c.Date, OdometerSource.Service, cancellationToken);
        await writer.SaveAsync(vehicle, nameof(ServiceRecord), record.Id, "Created", cancellationToken);
        return ServiceRecordDto.From(record);
    }
}

public sealed class UpdateServiceRecordHandler(IValidator<UpdateServiceRecordCommand> validator, VehicleRecordWriter writer, IRecordRepository records)
    : ICommandHandler<UpdateServiceRecordCommand, Result<ServiceRecordDto>>
{
    public async Task<Result<ServiceRecordDto>> HandleAsync(UpdateServiceRecordCommand c, CancellationToken cancellationToken = default)
    {
        if (await validator.ValidateToErrorAsync(c, cancellationToken) is { } error)
        {
            return error;
        }

        var record = await records.GetServiceAsync(c.RecordId, cancellationToken);
        var vehicle = record is null ? null : await writer.LoadEditableAsync(record.VehicleId, cancellationToken);
        if (record is null || vehicle is null)
        {
            return Error.NotFound("Service record");
        }

        var (oldDate, oldKm) = (record.Date, record.OdometerKm);
        record.Update(c.Date, Kilometres.Of(c.OdometerKm), c.Type, c.Category, c.Title, Money.Of(c.LabourCost),
            c.Description, c.Workshop, writer.Now);
        record.ClearItems();
        foreach (var item in c.Items)
        {
            record.AddItem(item.PartName, item.Quantity, Money.Of(item.UnitCost), item.Brand);
        }

        if (!await writer.MoveLinkedReadingAsync(vehicle, OdometerSource.Service, oldDate, oldKm, record.Date, record.OdometerKm, cancellationToken))
        {
            vehicle.ApplyOdometer(record.OdometerKm, writer.Now);
        }
        await writer.SaveAsync(vehicle, nameof(ServiceRecord), record.Id, "Updated", cancellationToken);
        return ServiceRecordDto.From(record);
    }
}

public sealed class AddExpenseHandler(IValidator<AddExpenseCommand> validator, VehicleRecordWriter writer, IRecordRepository records)
    : ICommandHandler<AddExpenseCommand, Result<ExpenseDto>>
{
    public async Task<Result<ExpenseDto>> HandleAsync(AddExpenseCommand c, CancellationToken cancellationToken = default)
    {
        if (await validator.ValidateToErrorAsync(c, cancellationToken) is { } error)
        {
            return error;
        }

        var vehicle = await writer.LoadEditableAsync(c.VehicleId, cancellationToken);
        if (vehicle is null)
        {
            return Error.NotFound("Vehicle");
        }

        var expense = new Expense(vehicle.Id, c.Date, c.Category, Money.Of(c.Amount), c.Description);
        records.Add(expense);
        await writer.SaveAsync(vehicle, nameof(Expense), expense.Id, "Created", cancellationToken);
        return ExpenseDto.From(expense);
    }
}

public sealed class UpdateExpenseHandler(IValidator<UpdateExpenseCommand> validator, VehicleRecordWriter writer, IRecordRepository records)
    : ICommandHandler<UpdateExpenseCommand, Result<ExpenseDto>>
{
    public async Task<Result<ExpenseDto>> HandleAsync(UpdateExpenseCommand c, CancellationToken cancellationToken = default)
    {
        if (await validator.ValidateToErrorAsync(c, cancellationToken) is { } error)
        {
            return error;
        }

        var expense = await records.GetExpenseAsync(c.RecordId, cancellationToken);
        var vehicle = expense is null ? null : await writer.LoadEditableAsync(expense.VehicleId, cancellationToken);
        if (expense is null || vehicle is null)
        {
            return Error.NotFound("Expense");
        }

        expense.Update(c.Date, c.Category, Money.Of(c.Amount), c.Description, writer.Now);
        await writer.SaveAsync(vehicle, nameof(Expense), expense.Id, "Updated", cancellationToken);
        return ExpenseDto.From(expense);
    }
}

/// <summary>
/// Deletes a fuel, service or expense record. Its odometer reading stays (readings are history), and
/// documents attached to it stay on the car, unattached, so no receipt is lost by accident.
/// </summary>
public sealed class DeleteRecordHandler(VehicleRecordWriter writer, IRecordRepository records, IDocumentRepository documents)
    : ICommandHandler<DeleteRecordCommand, Result>
{
    public async Task<Result> HandleAsync(DeleteRecordCommand c, CancellationToken cancellationToken = default)
    {
        (Guid VehicleId, Action Remove, LinkedRecordType Link, string Name)? found = c.Kind switch
        {
            RecordKind.Fuel => await records.GetFuelAsync(c.RecordId, cancellationToken) is { } f
                ? (f.VehicleId, () => records.Remove(f), LinkedRecordType.Fuel, nameof(FuelEntry)) : null,
            RecordKind.Service => await records.GetServiceAsync(c.RecordId, cancellationToken) is { } s
                ? (s.VehicleId, () => records.Remove(s), LinkedRecordType.Service, nameof(ServiceRecord)) : null,
            RecordKind.Expense => await records.GetExpenseAsync(c.RecordId, cancellationToken) is { } e
                ? (e.VehicleId, () => records.Remove(e), LinkedRecordType.Expense, nameof(Expense)) : null,
            _ => null,
        };

        var vehicle = found is null ? null : await writer.LoadEditableAsync(found.Value.VehicleId, cancellationToken);
        if (found is null || vehicle is null)
        {
            return Result.Failure(Error.NotFound("Record"));
        }

        foreach (var document in await documents.ListForRecordAsync(found.Value.Link, c.RecordId, cancellationToken))
        {
            document.Unlink(writer.Now);
        }

        found.Value.Remove();
        await writer.SaveAsync(vehicle, found.Value.Name, c.RecordId, "Deleted", cancellationToken);
        return Result.Success();
    }
}

// ---- Lists (read-only; ownership is checked first, then records are loaded by vehicle) ----

public sealed class ListOdometerHandler(ICurrentUser currentUser, IVehicleRepository vehicles, IRecordRepository records)
    : IQueryHandler<ListOdometerQuery, Result<IReadOnlyList<OdometerReadingDto>>>
{
    public async Task<Result<IReadOnlyList<OdometerReadingDto>>> HandleAsync(ListOdometerQuery q, CancellationToken cancellationToken = default)
    {
        if (await vehicles.GetForOwnerAsync(q.VehicleId, currentUser.UserId, cancellationToken) is null)
        {
            return Error.NotFound("Vehicle");
        }

        var list = await records.ListOdometerAsync(q.VehicleId, cancellationToken);
        return Result<IReadOnlyList<OdometerReadingDto>>.Success(
            list.OrderByDescending(r => r.RecordedAt).Select(OdometerReadingDto.From).ToList());
    }
}

public sealed class ListFuelHandler(ICurrentUser currentUser, IVehicleRepository vehicles, IRecordRepository records, IDocumentRepository documents)
    : IQueryHandler<ListFuelQuery, Result<IReadOnlyList<FuelEntryDto>>>
{
    public async Task<Result<IReadOnlyList<FuelEntryDto>>> HandleAsync(ListFuelQuery q, CancellationToken cancellationToken = default)
    {
        if (await vehicles.GetForOwnerAsync(q.VehicleId, currentUser.UserId, cancellationToken) is null)
        {
            return Error.NotFound("Vehicle");
        }

        var counts = await documents.CountByRecordAsync(q.VehicleId, cancellationToken);
        var list = await records.ListFuelAsync(q.VehicleId, cancellationToken);
        return Result<IReadOnlyList<FuelEntryDto>>.Success(list
            .OrderByDescending(f => f.Date).ThenByDescending(f => f.OdometerKm)
            .Select(f => FuelEntryDto.From(f, counts.GetValueOrDefault(f.Id)))
            .ToList());
    }
}

public sealed class ListServicesHandler(ICurrentUser currentUser, IVehicleRepository vehicles, IRecordRepository records, IDocumentRepository documents)
    : IQueryHandler<ListServicesQuery, Result<IReadOnlyList<ServiceRecordDto>>>
{
    public async Task<Result<IReadOnlyList<ServiceRecordDto>>> HandleAsync(ListServicesQuery q, CancellationToken cancellationToken = default)
    {
        if (await vehicles.GetForOwnerAsync(q.VehicleId, currentUser.UserId, cancellationToken) is null)
        {
            return Error.NotFound("Vehicle");
        }

        var counts = await documents.CountByRecordAsync(q.VehicleId, cancellationToken);
        var list = await records.ListServicesAsync(q.VehicleId, cancellationToken);
        return Result<IReadOnlyList<ServiceRecordDto>>.Success(list
            .OrderByDescending(s => s.Date).ThenByDescending(s => s.OdometerKm)
            .Select(s => ServiceRecordDto.From(s, counts.GetValueOrDefault(s.Id)))
            .ToList());
    }
}

public sealed class ListExpensesHandler(ICurrentUser currentUser, IVehicleRepository vehicles, IRecordRepository records, IDocumentRepository documents)
    : IQueryHandler<ListExpensesQuery, Result<IReadOnlyList<ExpenseDto>>>
{
    public async Task<Result<IReadOnlyList<ExpenseDto>>> HandleAsync(ListExpensesQuery q, CancellationToken cancellationToken = default)
    {
        if (await vehicles.GetForOwnerAsync(q.VehicleId, currentUser.UserId, cancellationToken) is null)
        {
            return Error.NotFound("Vehicle");
        }

        var counts = await documents.CountByRecordAsync(q.VehicleId, cancellationToken);
        var list = await records.ListExpensesAsync(q.VehicleId, cancellationToken);
        return Result<IReadOnlyList<ExpenseDto>>.Success(list
            .OrderByDescending(e => e.Date)
            .Select(e => ExpenseDto.From(e, counts.GetValueOrDefault(e.Id)))
            .ToList());
    }
}
