using Piston.Client.Offline;
using Piston.Contracts.Sync;
using SQLite;

namespace Piston.Mobile.Data;

/// <summary>
/// The phone's own database (SQLite file in the app's private data folder) behind <see cref="ILocalStore"/>.
/// Two tables: CachedResponses (the last JSON of every screen opened online, by user + URL) and
/// PendingOperations (writes made offline, waiting for SyncService). The shared Client code never sees SQLite.
/// </summary>
public sealed class LocalStore : ILocalStore
{
    private readonly Lazy<Task<SQLiteAsyncConnection>> _db;

    public LocalStore()
        : this(Path.Combine(FileSystem.AppDataDirectory, "piston.db3"))
    {
    }

    public LocalStore(string path)
    {
        _db = new Lazy<Task<SQLiteAsyncConnection>>(async () =>
        {
            var db = new SQLiteAsyncConnection(path, SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache);
            await db.CreateTableAsync<CachedResponseRow>();
            await db.CreateTableAsync<PendingOperationRow>();
            return db;
        });
    }

    public bool IsPersistent => true;

    public async Task<CachedResponse?> GetCachedAsync(string key)
    {
        var db = await _db.Value;
        var row = await db.FindAsync<CachedResponseRow>(key);
        return row is null ? null : new CachedResponse(row.Json, new DateTimeOffset(row.SavedAtUtcTicks, TimeSpan.Zero));
    }

    public async Task SaveCachedAsync(string key, string json, DateTimeOffset savedAt)
    {
        var db = await _db.Value;
        await db.InsertOrReplaceAsync(new CachedResponseRow { Key = key, Json = json, SavedAtUtcTicks = savedAt.UtcTicks });
    }

    public async Task<IReadOnlyList<PendingOperation>> ListPendingAsync(Guid ownerId)
    {
        var db = await _db.Value;
        var rows = await db.Table<PendingOperationRow>().Where(p => p.OwnerId == ownerId).OrderBy(p => p.QueuedAtUtcTicks).ToListAsync();
        return rows.Select(r => r.ToModel()).ToList();
    }

    public async Task SavePendingAsync(PendingOperation operation)
    {
        var db = await _db.Value;
        await db.InsertOrReplaceAsync(PendingOperationRow.From(operation));
    }

    public async Task DeletePendingAsync(Guid id)
    {
        var db = await _db.Value;
        await db.DeleteAsync<PendingOperationRow>(id);
    }

    public async Task ClearCacheAsync()
    {
        var db = await _db.Value;
        await db.DeleteAllAsync<CachedResponseRow>();
    }

    [Table("CachedResponses")]
    public sealed class CachedResponseRow
    {
        /// <summary>"{userId}:{api path and query}".</summary>
        [PrimaryKey]
        public string Key { get; set; } = string.Empty;

        public string Json { get; set; } = string.Empty;

        public long SavedAtUtcTicks { get; set; }
    }

    [Table("PendingOperations")]
    public sealed class PendingOperationRow
    {
        /// <summary>The client operation id: the same on every retry (server-side idempotency).</summary>
        [PrimaryKey]
        public Guid Id { get; set; }

        [Indexed]
        public Guid OwnerId { get; set; }

        public string Kind { get; set; } = string.Empty;

        public Guid VehicleId { get; set; }

        public string Summary { get; set; } = string.Empty;

        public string RequestJson { get; set; } = string.Empty;

        public long QueuedAtUtcTicks { get; set; }

        public string State { get; set; } = string.Empty;

        public string? Message { get; set; }

        public static PendingOperationRow From(PendingOperation p) => new()
        {
            Id = p.Id,
            OwnerId = p.OwnerId,
            Kind = p.Kind.ToString(),
            VehicleId = p.VehicleId,
            Summary = p.Summary,
            RequestJson = p.RequestJson,
            QueuedAtUtcTicks = p.QueuedAt.UtcTicks,
            State = p.State.ToString(),
            Message = p.Message,
        };

        public PendingOperation ToModel() => new()
        {
            Id = Id,
            OwnerId = OwnerId,
            Kind = Enum.Parse<SyncOperationKind>(Kind),
            VehicleId = VehicleId,
            Summary = Summary,
            RequestJson = RequestJson,
            QueuedAt = new DateTimeOffset(QueuedAtUtcTicks, TimeSpan.Zero),
            State = Enum.Parse<PendingState>(State),
            Message = Message,
        };
    }
}
