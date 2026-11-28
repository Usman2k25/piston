using Piston.Contracts.Dashboard;
using Piston.Contracts.Records;
using Piston.Contracts.Vehicles;

namespace Piston.Contracts.Sync;

public enum SyncOperationKind
{
    AddOdometer,
    AddFuel,
    AddService,
    AddExpense,
}

/// <summary>
/// One operation the phone queued while offline. <see cref="ClientOperationId"/> is created on the phone
/// once and reused on every retry: that is what lets the server apply it exactly once.
/// Exactly the request matching <see cref="Kind"/> is set.
/// </summary>
public sealed record SyncOperationRequest(
    Guid ClientOperationId,
    SyncOperationKind Kind,
    Guid VehicleId,
    DateTimeOffset QueuedAt,
    AddOdometerReadingRequest? Odometer = null,
    FuelEntryRequest? Fuel = null,
    ServiceRecordRequest? Service = null,
    ExpenseRequest? Expense = null);

public sealed record SyncPushRequest(IReadOnlyList<SyncOperationRequest> Operations);

public enum SyncOutcome
{
    Applied,
    Duplicate,
    Conflict,
    Rejected,
}

public sealed record SyncOperationResult(Guid ClientOperationId, SyncOutcome Outcome, Guid? ResultId, string? Message);

public sealed record SyncPushResponse(IReadOnlyList<SyncOperationResult> Results, DateTimeOffset ServerTime);

public sealed record SyncPullResponse(
    DateTimeOffset ServerTime, IReadOnlyList<VehicleResponse> Vehicles, IReadOnlyList<Guid> AllVehicleIds, DashboardSummaryResponse Dashboard);
