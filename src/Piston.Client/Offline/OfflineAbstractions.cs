using Piston.Contracts.Sync;

namespace Piston.Client.Offline;

/// <summary>Is there a network? Mobile wraps MAUI's Connectivity; the web assumes it is online.</summary>
public interface IConnectivity
{
    bool IsOnline { get; }

    /// <summary>Raised with the new value when the network comes or goes.</summary>
    event Action<bool>? Changed;
}

/// <summary>The web PWA is online-only (its service worker caches the app shell, not data).</summary>
public sealed class AlwaysOnline : IConnectivity
{
    public bool IsOnline => true;

    public event Action<bool>? Changed
    {
        add { }
        remove { }
    }
}

public enum PendingState
{
    /// <summary>Waiting for a connection.</summary>
    Pending,

    /// <summary>The server refused it (conflict or invalid). Kept until the user dismisses or retries it.</summary>
    Conflict,
}

/// <summary>
/// A write made while offline. <see cref="Id"/> is the client operation id sent to the server on every
/// attempt, so it is applied exactly once however often it is retried.
/// </summary>
public sealed class PendingOperation
{
    public Guid Id { get; set; }

    public Guid OwnerId { get; set; }

    public SyncOperationKind Kind { get; set; }

    public Guid VehicleId { get; set; }

    /// <summary>What the user sees in the queue ("Fuel 40 L, Rs 11,200 · 2018 Honda Civic").</summary>
    public string Summary { get; set; } = string.Empty;

    /// <summary>The <see cref="SyncOperationRequest"/> as JSON.</summary>
    public string RequestJson { get; set; } = string.Empty;

    public DateTimeOffset QueuedAt { get; set; }

    public PendingState State { get; set; }

    /// <summary>The server's reason when <see cref="State"/> is Conflict.</summary>
    public string? Message { get; set; }
}

/// <summary>A GET response saved for offline reading.</summary>
public sealed record CachedResponse(string Json, DateTimeOffset SavedAt);

/// <summary>
/// The device's own storage: cached GET responses and the pending-operations queue. Mobile implements it with
/// SQLite (Piston.Mobile/Data/LocalStore.cs). The web registers <see cref="NoLocalStore"/>, which turns every
/// offline feature off.
/// </summary>
public interface ILocalStore
{
    /// <summary>False = nothing is kept (web): reads go straight to the API and writes are never queued.</summary>
    bool IsPersistent { get; }

    Task<CachedResponse?> GetCachedAsync(string key);

    Task SaveCachedAsync(string key, string json, DateTimeOffset savedAt);

    Task<IReadOnlyList<PendingOperation>> ListPendingAsync(Guid ownerId);

    /// <summary>Insert or update by <see cref="PendingOperation.Id"/>.</summary>
    Task SavePendingAsync(PendingOperation operation);

    Task DeletePendingAsync(Guid id);

    /// <summary>Forgets every saved screen (not the pending writes, which would lose data).</summary>
    Task ClearCacheAsync();
}

public sealed class NoLocalStore : ILocalStore
{
    public bool IsPersistent => false;

    public Task<CachedResponse?> GetCachedAsync(string key) => Task.FromResult<CachedResponse?>(null);

    public Task SaveCachedAsync(string key, string json, DateTimeOffset savedAt) => Task.CompletedTask;

    public Task<IReadOnlyList<PendingOperation>> ListPendingAsync(Guid ownerId) => Task.FromResult<IReadOnlyList<PendingOperation>>([]);

    public Task SavePendingAsync(PendingOperation operation) =>
        throw new InvalidOperationException("This device keeps no offline queue.");

    public Task DeletePendingAsync(Guid id) => Task.CompletedTask;

    public Task ClearCacheAsync() => Task.CompletedTask;
}

/// <summary>Whether the screen is showing saved (offline) data, and from when. The layout shows a banner.</summary>
public sealed class CacheStatus
{
    public DateTimeOffset? ShowingSavedDataFrom { get; private set; }

    public event Action? Changed;

    internal void ServedFromCache(DateTimeOffset savedAt)
    {
        if (ShowingSavedDataFrom != savedAt)
        {
            ShowingSavedDataFrom = savedAt;
            Changed?.Invoke();
        }
    }

    internal void ServedLive()
    {
        if (ShowingSavedDataFrom is not null)
        {
            ShowingSavedDataFrom = null;
            Changed?.Invoke();
        }
    }
}
