using Piston.Application.Common;
using Piston.Application.Costs;
using Piston.Application.Jobs;
using Piston.Domain.Common;
using Piston.Domain.Records;
using Piston.Domain.Vehicles;

namespace Piston.Application.Records;

/// <summary>
/// The steps every record write shares, in one place so no handler can forget one:
/// 1. load the car by Id AND the caller's id (someone else's car = not found),
/// 2. refuse changes to a sold car,
/// 3. keep the odometer history (reading + flag) and the car's current odometer in step,
/// 4. audit, save once, then invalidate the cached cost summary,
/// 5. after the save: queue an IndexRecord job (for fuel, service, expense) and tell the owner's screens.
/// </summary>
public sealed class VehicleRecordWriter(
    ICurrentUser currentUser,
    IVehicleRepository vehicles,
    IRecordRepository records,
    IAuditLog audit,
    IUnitOfWork unitOfWork,
    ICostCacheInvalidator costCache,
    JobScheduler jobs,
    INotificationPublisher notifications,
    IClock clock)
{
    public DateTimeOffset Now => clock.UtcNow;

    /// <summary>The caller's car, ready to take new records; null when it is not theirs or does not exist.</summary>
    public async Task<Vehicle?> LoadEditableAsync(Guid vehicleId, CancellationToken cancellationToken)
    {
        var vehicle = await vehicles.GetForOwnerAsync(vehicleId, currentUser.UserId, cancellationToken);
        vehicle?.EnsureEditable();
        return vehicle;
    }

    /// <summary>
    /// Stores a reading taken on <paramref name="date"/>. It is flagged when lower than the latest reading
    /// before that moment (so back-filling old history in any order does not raise false alarms).
    /// </summary>
    public async Task<OdometerReading> RecordOdometerAsync(
        Vehicle vehicle, int km, DateOnly? date, OdometerSource source, CancellationToken cancellationToken)
    {
        var at = date is { } day ? RecordTime.ToTimestamp(day, clock) : clock.UtcNow;
        var previous = await records.GetLatestOdometerBeforeAsync(vehicle.Id, at, cancellationToken);
        var reading = OdometerReading.Record(vehicle.Id, Kilometres.Of(km), at, source, previous?.ReadingKm);
        records.Add(reading);
        vehicle.ApplyOdometer(reading.ReadingKm, clock.UtcNow);
        return reading;
    }

    /// <summary>Record types whose text the AI will search (Phase 6). Odometer readings and bookings are not indexed.</summary>
    public static bool IsIndexed(string entityType) => entityType is nameof(FuelEntry) or nameof(ServiceRecord) or nameof(Expense);

    public async Task SaveAsync(Vehicle vehicle, string entityType, Guid entityId, string action, CancellationToken cancellationToken)
    {
        audit.Record(entityType, entityId, action, vehicle.Id);
        // Deletes queue one too: the job finds the record gone and removes its chunk from the AI's search.
        var index = IsIndexed(entityType)
            ?jobs.Add(vehicle.OwnerId, Domain.Jobs.JobType.IndexRecord, new IndexRecordPayload(vehicle.Id, entityType, entityId))
            : null;

        await unitOfWork.SaveChangesAsync(cancellationToken); // the record, its audit row and its job: one transaction
        costCache.Invalidate(vehicle.OwnerId, vehicle.Id);

        if (index is not null)
        {
            await jobs.StartAsync(index, cancellationToken);
        }

        await notifications.DashboardChangedAsync(vehicle.OwnerId, new DashboardChange(vehicle.Id, $"{entityType}:{action}"), cancellationToken);
    }
}
