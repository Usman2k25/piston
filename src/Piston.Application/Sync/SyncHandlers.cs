using Piston.Application.Common;
using Piston.Application.Dashboard;
using Piston.Application.Records;
using Piston.Application.Vehicles;
using Piston.Domain.Common;
using Piston.Domain.Sync;

namespace Piston.Application.Sync;

/// <summary>Offline operations already applied, by the phone's client operation id.</summary>
public interface IProcessedOperationRepository
{
    Task<ProcessedOperation?> GetAsync(Guid clientOperationId, CancellationToken cancellationToken = default);

    void Add(ProcessedOperation operation);

    /// <summary>Forgets a marker that was added but must not be saved (the operation failed).</summary>
    void Remove(ProcessedOperation operation);
}

/// <summary>What the phone may do offline: add records. Edits and deletes need a connection.</summary>
public enum SyncOperationKind
{
    AddOdometer,
    AddFuel,
    AddService,
    AddExpense,
}

/// <summary>One queued offline operation. Exactly the command matching <see cref="Kind"/> is set.</summary>
public sealed record SyncOperation(
    Guid ClientOperationId,
    SyncOperationKind Kind,
    AddOdometerReadingCommand? Odometer = null,
    AddFuelEntryCommand? Fuel = null,
    AddServiceRecordCommand? Service = null,
    AddExpenseCommand? Expense = null);

public sealed record PushSyncCommand(IReadOnlyList<SyncOperation> Operations);

public enum SyncOutcome
{
    /// <summary>Saved now.</summary>
    Applied,

    /// <summary>Saved by an earlier push (the phone did not get the answer): nothing new was created.</summary>
    Duplicate,

    /// <summary>The server's data changed so the operation no longer fits (car sold or deleted, a rule broke). Shown to the user.</summary>
    Conflict,

    /// <summary>Invalid input. Shown to the user; retrying will not help.</summary>
    Rejected,
}

public sealed record SyncOperationResultDto(Guid ClientOperationId, SyncOutcome Outcome, Guid? ResultId, string? Message);

public sealed record SyncPushResultDto(IReadOnlyList<SyncOperationResultDto> Results, DateTimeOffset ServerTime);

/// <summary>
/// Applies a phone's offline queue in order, each operation exactly once:
/// 1. client id already in ProcessedOperations → Duplicate (same result id, nothing created);
/// 2. otherwise a marker is added to the unit of work, then the normal add handler runs (same validation,
///    ownership and rules as online). Its single SaveChanges stores the record AND the marker together,
///    so a crash can never leave a record without its marker (no duplicate on retry);
/// 3. a failed operation drops its marker and is reported as Conflict or Rejected.
/// </summary>
public sealed class PushSyncHandler(
    ICurrentUser currentUser,
    IProcessedOperationRepository processed,
    ICommandHandler<AddOdometerReadingCommand, Result<OdometerReadingDto>> addOdometer,
    ICommandHandler<AddFuelEntryCommand, Result<FuelEntryDto>> addFuel,
    ICommandHandler<AddServiceRecordCommand, Result<ServiceRecordDto>> addService,
    ICommandHandler<AddExpenseCommand, Result<ExpenseDto>> addExpense,
    IUnitOfWork unitOfWork,
    INotificationPublisher notifications,
    IClock clock) : ICommandHandler<PushSyncCommand, Result<SyncPushResultDto>>
{
    public const int MaxBatch = 100;

    public async Task<Result<SyncPushResultDto>> HandleAsync(PushSyncCommand c, CancellationToken cancellationToken = default)
    {
        if (c.Operations.Count > MaxBatch)
        {
            return Error.Validation($"Send at most {MaxBatch} operations per push.");
        }

        var owner = currentUser.UserId;
        var results = new List<SyncOperationResultDto>();
        foreach (var op in c.Operations)
        {
            results.Add(await ApplyOnceAsync(owner, op, cancellationToken));
        }

        var applied = results.Count(r => r.Outcome == SyncOutcome.Applied);
        if (applied > 0)
        {
            await notifications.RecordsSyncedAsync(owner, applied, cancellationToken);
        }

        return new SyncPushResultDto(results, clock.UtcNow);
    }

    private async Task<SyncOperationResultDto> ApplyOnceAsync(Guid owner, SyncOperation op, CancellationToken ct)
    {
        if (op.ClientOperationId == Guid.Empty)
        {
            return new(op.ClientOperationId, SyncOutcome.Rejected, null, "The operation has no client id.");
        }

        if (await processed.GetAsync(op.ClientOperationId, ct) is { } done)
        {
            // Another account cannot learn anything from someone else's id: it is simply refused.
            return done.OwnerId == owner
                ? new(op.ClientOperationId, SyncOutcome.Duplicate, done.ResultId, null)
                : new(op.ClientOperationId, SyncOutcome.Rejected, null, "This operation id is already used.");
        }

        var marker = new ProcessedOperation(op.ClientOperationId, owner, null);
        processed.Add(marker);

        (Guid Id, Error? Error) outcome;
        try
        {
            outcome = await DispatchAsync(op, ct);
        }
        catch (DomainException ex)
        {
            outcome = (Guid.Empty, Error.Conflict(ex.Code, ex.Message));
        }

        if (outcome.Error is { } error)
        {
            processed.Remove(marker);
            var kind = error.Type == ErrorType.Validation ? SyncOutcome.Rejected : SyncOutcome.Conflict;
            var details = error.Details is null ? string.Empty : " " + string.Join(" ", error.Details.SelectMany(d => d.Value));
            return new(op.ClientOperationId, kind, null, error.Message + details);
        }

        marker.SetResult(outcome.Id, clock.UtcNow);
        await unitOfWork.SaveChangesAsync(ct); // the marker already exists (saved with the record); this only adds its result id
        return new(op.ClientOperationId, SyncOutcome.Applied, outcome.Id, null);
    }

    private async Task<(Guid Id, Error? Error)> DispatchAsync(SyncOperation op, CancellationToken ct)
    {
        static (Guid, Error?) From<T>(Result<T> r, Func<T, Guid> id) => r.IsSuccess ? (id(r.Value), null) : (Guid.Empty, r.Error);
        var missing = (Guid.Empty, (Error?)Error.Validation($"{op.Kind} needs its record data."));

        return op.Kind switch
        {
            SyncOperationKind.AddOdometer => op.Odometer is { } o ? From(await addOdometer.HandleAsync(o, ct), r => r.Id) : missing,
            SyncOperationKind.AddFuel => op.Fuel is { } f ? From(await addFuel.HandleAsync(f, ct), r => r.Id) : missing,
            SyncOperationKind.AddService => op.Service is { } s ? From(await addService.HandleAsync(s, ct), r => r.Id) : missing,
            SyncOperationKind.AddExpense => op.Expense is { } e ? From(await addExpense.HandleAsync(e, ct), r => r.Id) : missing,
            _ => (Guid.Empty, Error.Validation("Unknown operation.")),
        };
    }
}

// ---- Pull: a snapshot for the phone's cache ----

/// <param name="Since">Only cars changed after this moment; null = all.</param>
public sealed record PullSyncQuery(DateTimeOffset? Since);

/// <param name="ServerTime">Pass this as "since" next time.</param>
public sealed record SyncPullDto(DateTimeOffset ServerTime, IReadOnlyList<VehicleDto> Vehicles, IReadOnlyList<Guid> AllVehicleIds, DashboardSummaryDto Dashboard);

/// <summary>
/// What the phone stores for offline reading: changed cars, the ids of all cars (so it can drop deleted ones)
/// and the dashboard summary. Record lists are cached as the phone opens them.
/// </summary>
public sealed class PullSyncHandler(
    ICurrentUser currentUser,
    IVehicleRepository vehicles,
    VehicleDtoMapper mapper,
    IQueryHandler<GetDashboardSummaryQuery, Result<DashboardSummaryDto>> dashboard,
    IClock clock) : IQueryHandler<PullSyncQuery, Result<SyncPullDto>>
{
    public async Task<Result<SyncPullDto>> HandleAsync(PullSyncQuery q, CancellationToken cancellationToken = default)
    {
        var now = clock.UtcNow;
        var cars = await vehicles.ListForOwnerAsync(currentUser.UserId, cancellationToken);
        var changed = new List<VehicleDto>();
        foreach (var car in cars.Where(c => q.Since is null || c.UpdatedAt > q.Since))
        {
            changed.Add(await mapper.ToDtoAsync(car, cancellationToken));
        }

        var summary = await dashboard.HandleAsync(new GetDashboardSummaryQuery(), cancellationToken);
        return new SyncPullDto(now, changed, cars.Select(c => c.Id).ToList(), summary.Value);
    }
}
