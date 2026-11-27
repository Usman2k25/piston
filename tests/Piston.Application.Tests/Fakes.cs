using Piston.Application.Common;
using Piston.Domain.Passports;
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
