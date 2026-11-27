using Piston.Application.Common;
using Piston.Application.Costs;
using Piston.Domain.Documents;
using Piston.Domain.Passports;
using Piston.Domain.Rentals;
using Piston.Domain.Records;
using Piston.Domain.Vehicles;

namespace Piston.Application.Tests;

// Hand-written fakes: they replace the EF Core implementations in tests (Liskov substitution:
// the handlers cannot tell the difference).

internal sealed class FakeClock : IClock
{
    public DateTimeOffset UtcNow { get; set; } = new(2026, 11, 27, 10, 0, 0, TimeSpan.Zero);

    public DateOnly Today => DateOnly.FromDateTime(UtcNow.UtcDateTime);
}

internal sealed class FakeCurrentUser(Guid userId) : ICurrentUser
{
    public bool IsAuthenticated => true;

    public Guid UserId { get; } = userId;

    public bool IsInRole(string role) => role == "Owner";
}

internal sealed class FakeUnitOfWork : IUnitOfWork
{
    public int Saves { get; private set; }

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        Saves++;
        return Task.FromResult(1);
    }
}

internal sealed class FakeAuditLog : IAuditLog
{
    public List<(string EntityType, Guid EntityId, string Action)> Events { get; } = [];

    public void Record(string entityType, Guid entityId, string action, Guid? vehicleId = null) =>
        Events.Add((entityType, entityId, action));
}

internal sealed class FakeVehicleRepository : IVehicleRepository
{
    public List<Vehicle> Items { get; } = [];

    public Task<Vehicle?> GetForOwnerAsync(Guid vehicleId, Guid ownerId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.FirstOrDefault(v => v.Id == vehicleId && v.OwnerId == ownerId));

    public Task<IReadOnlyList<Vehicle>> ListForOwnerAsync(Guid ownerId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Vehicle>>(Items.Where(v => v.OwnerId == ownerId).ToList());

    public void Add(Vehicle vehicle) => Items.Add(vehicle);

    public void Remove(Vehicle vehicle) => Items.Remove(vehicle);
}

internal sealed class FakeRecordRepository : IRecordRepository
{
    public List<OdometerReading> Odometer { get; } = [];

    public List<FuelEntry> Fuel { get; } = [];

    public List<ServiceRecord> Services { get; } = [];

    public List<Expense> Expenses { get; } = [];

    public Task<OdometerReading?> GetLatestOdometerAsync(Guid vehicleId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Odometer.Where(r => r.VehicleId == vehicleId).MaxBy(r => r.RecordedAt));

    public Task<OdometerReading?> GetLatestOdometerBeforeAsync(Guid vehicleId, DateTimeOffset at, CancellationToken cancellationToken = default) =>
        Task.FromResult(Odometer.Where(r => r.VehicleId == vehicleId && r.RecordedAt <= at).MaxBy(r => r.RecordedAt));

    public Task<IReadOnlyList<OdometerReading>> ListOdometerAsync(Guid vehicleId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OdometerReading>>(Odometer.Where(r => r.VehicleId == vehicleId).ToList());

    public Task<IReadOnlyList<FuelEntry>> ListFuelAsync(Guid vehicleId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<FuelEntry>>(Fuel.Where(r => r.VehicleId == vehicleId).ToList());

    public Task<IReadOnlyList<ServiceRecord>> ListServicesAsync(Guid vehicleId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ServiceRecord>>(Services.Where(r => r.VehicleId == vehicleId).ToList());

    public Task<IReadOnlyList<Expense>> ListExpensesAsync(Guid vehicleId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Expense>>(Expenses.Where(r => r.VehicleId == vehicleId).ToList());

    public Task<FuelEntry?> GetFuelAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Fuel.FirstOrDefault(r => r.Id == id));

    public Task<ServiceRecord?> GetServiceAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Services.FirstOrDefault(r => r.Id == id));

    public Task<Expense?> GetExpenseAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Expenses.FirstOrDefault(r => r.Id == id));

    public void Add(OdometerReading reading) => Odometer.Add(reading);

    public void Add(FuelEntry entry) => Fuel.Add(entry);

    public void Add(ServiceRecord record) => Services.Add(record);

    public void Add(Expense expense) => Expenses.Add(expense);

    public void Remove(FuelEntry entry) => Fuel.Remove(entry);

    public void Remove(ServiceRecord record) => Services.Remove(record);

    public void Remove(Expense expense) => Expenses.Remove(expense);
}

internal sealed class FakeDocumentRepository : IDocumentRepository
{
    public List<Document> Items { get; } = [];

    public Task<Document?> GetForOwnerAsync(Guid documentId, Guid ownerId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.FirstOrDefault(d => d.Id == documentId && d.OwnerId == ownerId));

    public Task<IReadOnlyList<Document>> ListForVehicleAsync(Guid vehicleId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Document>>(Items.Where(d => d.VehicleId == vehicleId).ToList());

    public Task<IReadOnlyList<Document>> ListForRecordAsync(LinkedRecordType type, Guid recordId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Document>>(Items.Where(d => d.LinkedRecordType == type && d.LinkedRecordId == recordId).ToList());

    public Task<IReadOnlyDictionary<Guid, int>> CountByRecordAsync(Guid vehicleId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyDictionary<Guid, int>>(Items
            .Where(d => d.VehicleId == vehicleId && d.LinkedRecordId is not null)
            .GroupBy(d => d.LinkedRecordId!.Value)
            .ToDictionary(g => g.Key, g => g.Count()));

    public void Add(Document document) => Items.Add(document);

    public void Remove(Document document) => Items.Remove(document);
}

/// <summary>Files kept in a dictionary; signed URLs are fake but recognisable.</summary>
internal sealed class FakeFileStorage : IFileStorage
{
    public Dictionary<string, byte[]> Files { get; } = [];

    public async Task UploadAsync(string key, Stream content, string contentType, CancellationToken cancellationToken = default)
    {
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken);
        Files[key] = buffer.ToArray();
    }

    public Task<string> GetSignedUrlAsync(string key, TimeSpan lifetime, CancellationToken cancellationToken = default) =>
        Task.FromResult($"https://storage.test/{key}?ttl={(int)lifetime.TotalSeconds}");

    public Task<IReadOnlyDictionary<string, string>> GetSignedUrlsAsync(IReadOnlyCollection<string> keys, TimeSpan lifetime, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyDictionary<string, string>>(keys.ToDictionary(k => k, k => $"https://storage.test/{k}"));

    public Task DeleteAsync(IReadOnlyCollection<string> keys, CancellationToken cancellationToken = default)
    {
        foreach (var key in keys)
        {
            Files.Remove(key);
        }

        return Task.CompletedTask;
    }
}

internal sealed class FakeCostCacheInvalidator : ICostCacheInvalidator
{
    public List<(Guid Owner, Guid Vehicle)> Invalidated { get; } = [];

    public void Invalidate(Guid ownerId, Guid vehicleId) => Invalidated.Add((ownerId, vehicleId));
}

/// <summary>Only what Phase 3 handlers touch (booking lookup for document links).</summary>
internal sealed class FakeRentalRepository : IRentalRepository
{
    public Task<Customer?> GetCustomerForOwnerAsync(Guid customerId, Guid ownerId, CancellationToken cancellationToken = default) => Task.FromResult<Customer?>(null);

    public Task<IReadOnlyList<Customer>> ListCustomersAsync(Guid ownerId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<Customer>>([]);

    public Task<VehicleRentalSettings?> GetSettingsAsync(Guid vehicleId, CancellationToken cancellationToken = default) => Task.FromResult<VehicleRentalSettings?>(null);

    public Task<RentalBooking?> GetBookingForOwnerAsync(Guid bookingId, Guid ownerId, CancellationToken cancellationToken = default) => Task.FromResult<RentalBooking?>(null);

    public Task<IReadOnlyList<RentalBooking>> ListBookingsForVehicleAsync(Guid vehicleId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<RentalBooking>>([]);

    public Task<IReadOnlyList<RentalBooking>> ListBlockingBookingsAsync(Guid vehicleId, DateOnly from, DateOnly to, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<RentalBooking>>([]);

    public void Add(Customer customer)
    {
    }

    public void Add(VehicleRentalSettings settings)
    {
    }

    public void Add(RentalBooking booking)
    {
    }
}

/// <summary>Unused by Phase 2 handlers; here so the fake set is complete for later phases.</summary>
internal sealed class FakePassportRepository : IPassportRepository
{
    public List<PassportShare> Items { get; } = [];

    public Task<PassportShare?> GetByTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.FirstOrDefault(p => p.TokenHash == tokenHash));

    public Task<PassportShare?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.FirstOrDefault(p => p.Id == id));

    public Task<IReadOnlyList<PassportShare>> ListForVehicleAsync(Guid vehicleId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<PassportShare>>(Items.Where(p => p.VehicleId == vehicleId).ToList());

    public void Add(PassportShare share) => Items.Add(share);
}
