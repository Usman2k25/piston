using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using Piston.Client.Auth;
using Piston.Contracts.Records;
using Piston.Contracts.Sync;

namespace Piston.Client.Offline;

/// <summary>
/// Owns the offline queue. Writes made offline are saved as <see cref="PendingOperation"/>s; when the
/// network returns (<see cref="IConnectivity.Changed"/>) or the user taps "Sync now", they are pushed in one
/// batch. Applied and Duplicate results leave the queue; Conflict and Rejected ones stay, with the server's
/// reason, until the user dismisses them. After a push the cache is refreshed from /api/sync/pull.
/// Shared code (Client project): the mobile host only supplies SQLite and connectivity.
/// </summary>
public sealed class SyncService(ILocalStore store, IConnectivity connectivity, AuthSession session, IServiceProvider services, TimeProvider time)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _started;

    /// <summary>True on mobile (SQLite); false on the web, where writes go straight to the API.</summary>
    public bool IsOfflineCapable => store.IsPersistent;

    public bool IsOnline => connectivity.IsOnline;

    public IReadOnlyList<PendingOperation> Queue { get; private set; } = [];

    public int PendingCount => Queue.Count(p => p.State == PendingState.Pending);

    public IEnumerable<PendingOperation> Conflicts => Queue.Where(p => p.State == PendingState.Conflict);

    public bool IsSyncing { get; private set; }

    public DateTimeOffset? LastSyncAt { get; private set; }

    public event Action? Changed;

    /// <summary>Called once by the app: sync whenever the network comes back or someone signs in.</summary>
    public void Start()
    {
        if (_started || !IsOfflineCapable)
        {
            return;
        }

        _started = true;
        connectivity.Changed += online =>
        {
            Changed?.Invoke();
            if (online)
            {
                _ = SyncNowAsync();
            }
        };
        session.Changed += () => _ = RefreshThenSyncAsync();
        _ = RefreshThenSyncAsync();
    }

    public async Task QueueAsync(SyncOperationRequest request, string summary)
    {
        var owner = session.User?.Id ?? throw new InvalidOperationException("Sign in first.");
        await store.SavePendingAsync(new PendingOperation
        {
            Id = request.ClientOperationId,
            OwnerId = owner,
            Kind = request.Kind,
            VehicleId = request.VehicleId,
            Summary = summary,
            RequestJson = JsonSerializer.Serialize(request, Json),
            QueuedAt = request.QueuedAt,
            State = PendingState.Pending,
        });
        await RefreshAsync();
    }

    /// <summary>Online write on mobile: the same push endpoint, so a retry after a lost answer is not a duplicate.</summary>
    public async Task<SyncOperationResult> SendNowAsync(SyncOperationRequest request, CancellationToken ct = default)
    {
        var response = await Api.PushAsync(new SyncPushRequest([request]), ct);
        return response.Results.Single();
    }

    /// <summary>Pushes every pending operation. Returns how many the server applied now.</summary>
    public async Task<int> SyncNowAsync()
    {
        if (!IsOfflineCapable || !connectivity.IsOnline || session.User is not { } user)
        {
            return 0;
        }

        if (!await _gate.WaitAsync(0))
        {
            return 0; // a sync is already running
        }

        IsSyncing = true;
        Changed?.Invoke();
        var applied = 0;
        try
        {
            var pending = (await store.ListPendingAsync(user.Id))
                .Where(p => p.State == PendingState.Pending)
                .OrderBy(p => p.QueuedAt)
                .ToList();
            if (pending.Count > 0)
            {
                var requests = pending.Select(p => JsonSerializer.Deserialize<SyncOperationRequest>(p.RequestJson, Json)!).ToList();
                var response = await Api.PushAsync(new SyncPushRequest(requests));
                foreach (var result in response.Results)
                {
                    var op = pending.First(p => p.Id == result.ClientOperationId);
                    if (result.Outcome is SyncOutcome.Applied or SyncOutcome.Duplicate)
                    {
                        applied += result.Outcome == SyncOutcome.Applied ? 1 : 0;
                        await store.DeletePendingAsync(op.Id);
                    }
                    else
                    {
                        op.State = PendingState.Conflict;
                        op.Message = result.Message;
                        await store.SavePendingAsync(op);
                    }
                }
            }

            await RefreshCacheAsync(user.Id);
            LastSyncAt = time.GetUtcNow();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or ApiException)
        {
            // Still offline or the server is down: everything stays queued for the next try.
        }
        finally
        {
            IsSyncing = false;
            _gate.Release();
            await RefreshAsync();
        }

        return applied;
    }

    /// <summary>Drops a refused operation from the queue (the user has seen why).</summary>
    public async Task DismissAsync(Guid id)
    {
        await store.DeletePendingAsync(id);
        await RefreshAsync();
    }

    public async Task RefreshAsync()
    {
        Queue = session.User is { } user && IsOfflineCapable ? await store.ListPendingAsync(user.Id) : [];
        Changed?.Invoke();
    }

    /// <summary>A short line for the queue, e.g. "Fuel 40 L · Rs 11,200".</summary>
    public static string Describe(SyncOperationRequest r) => r switch
    {
        { Fuel: { } f } => $"Fuel {f.Litres:0.##} L · Rs {f.TotalPrice:N0} · {f.OdometerKm:N0} km",
        { Service: { } s } => $"Service: {s.Title} · {s.OdometerKm:N0} km",
        { Expense: { } e } => $"Expense: {e.Category} · Rs {e.Amount:N0}",
        { Odometer: { } o } => $"Odometer {o.ReadingKm:N0} km",
        _ => r.Kind.ToString(),
    };

    private SyncApiClient Api => services.GetRequiredService<SyncApiClient>();

    private async Task RefreshThenSyncAsync()
    {
        await RefreshAsync();
        await SyncNowAsync();
    }

    /// <summary>Stores the pull snapshot under the same keys the pages read, so offline screens show the latest data.</summary>
    private async Task RefreshCacheAsync(Guid userId)
    {
        var pull = await Api.PullAsync(null);
        var now = time.GetUtcNow();
        await store.SaveCachedAsync(OfflineCacheHandler.KeyFor(userId, "api/vehicles"), JsonSerializer.Serialize(pull.Vehicles, Json), now);
        await store.SaveCachedAsync(OfflineCacheHandler.KeyFor(userId, "api/dashboard/summary"), JsonSerializer.Serialize(pull.Dashboard, Json), now);
        foreach (var car in pull.Vehicles)
        {
            await store.SaveCachedAsync(OfflineCacheHandler.KeyFor(userId, $"api/vehicles/{car.Id}"), JsonSerializer.Serialize(car, Json), now);
        }
    }
}

public enum SaveOutcome
{
    /// <summary>The server has it.</summary>
    Saved,

    /// <summary>Kept on this device; it will be sent when the connection returns.</summary>
    Queued,
}

/// <summary>
/// What the add-record forms call instead of <see cref="RecordsApiClient"/> directly. Web: a normal API call.
/// Mobile online: a one-operation sync push (idempotent). Mobile offline, or the request never arrives:
/// queued with the same operation id, so sending it again later cannot create a second record.
/// </summary>
public sealed class OfflineRecordWriter(RecordsApiClient records, SyncService sync, TimeProvider time)
{
    public Task<SaveOutcome> AddFuelAsync(Guid vehicleId, FuelEntryRequest r, CancellationToken ct = default) =>
        SaveAsync(Op(SyncOperationKind.AddFuel, vehicleId) with { Fuel = r }, () => records.AddFuelAsync(vehicleId, r, ct), ct);

    public Task<SaveOutcome> AddServiceAsync(Guid vehicleId, ServiceRecordRequest r, CancellationToken ct = default) =>
        SaveAsync(Op(SyncOperationKind.AddService, vehicleId) with { Service = r }, () => records.AddServiceAsync(vehicleId, r, ct), ct);

    public Task<SaveOutcome> AddExpenseAsync(Guid vehicleId, ExpenseRequest r, CancellationToken ct = default) =>
        SaveAsync(Op(SyncOperationKind.AddExpense, vehicleId) with { Expense = r }, () => records.AddExpenseAsync(vehicleId, r, ct), ct);

    public Task<SaveOutcome> AddOdometerAsync(Guid vehicleId, AddOdometerReadingRequest r, CancellationToken ct = default) =>
        SaveAsync(Op(SyncOperationKind.AddOdometer, vehicleId) with { Odometer = r }, () => records.AddOdometerAsync(vehicleId, r, ct), ct);

    private SyncOperationRequest Op(SyncOperationKind kind, Guid vehicleId) => new(Guid.NewGuid(), kind, vehicleId, time.GetUtcNow());

    private async Task<SaveOutcome> SaveAsync(SyncOperationRequest op, Func<Task> direct, CancellationToken ct)
    {
        if (!sync.IsOfflineCapable)
        {
            await direct();
            return SaveOutcome.Saved;
        }

        if (!sync.IsOnline)
        {
            await sync.QueueAsync(op, SyncService.Describe(op));
            return SaveOutcome.Queued;
        }

        SyncOperationResult result;
        try
        {
            result = await sync.SendNowAsync(op, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !ct.IsCancellationRequested))
        {
            await sync.QueueAsync(op, SyncService.Describe(op));
            return SaveOutcome.Queued;
        }

        return result.Outcome switch
        {
            SyncOutcome.Applied or SyncOutcome.Duplicate => SaveOutcome.Saved,
            SyncOutcome.Rejected => throw new ApiException(System.Net.HttpStatusCode.BadRequest, result.Message ?? "Not saved."),
            _ => throw new ApiException(System.Net.HttpStatusCode.Conflict, result.Message ?? "Not saved."),
        };
    }
}
