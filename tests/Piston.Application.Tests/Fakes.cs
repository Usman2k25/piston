using Piston.Application.Common;
using Piston.Application.Costs;
using Piston.Application.Passports;
using Piston.Application.Rentals;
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

    public Task<Vehicle?> GetByIdAsync(Guid vehicleId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.FirstOrDefault(v => v.Id == vehicleId));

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

    public Task<IReadOnlyList<OdometerReading>> ListOdometerForUpdateAsync(Guid vehicleId, CancellationToken cancellationToken = default) =>
        ListOdometerAsync(vehicleId, cancellationToken);

    public Task<OdometerReading?> GetOdometerAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Odometer.FirstOrDefault(r => r.Id == id));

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

    public void Remove(OdometerReading reading) => Odometer.Remove(reading);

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

    public Task<byte[]> DownloadAsync(string key, CancellationToken cancellationToken = default) =>
        Files.TryGetValue(key, out var bytes) ? Task.FromResult(bytes) : throw new FileStorageUnavailableException($"No file {key}.");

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

/// <summary>In-memory customers, settings and bookings. Ownership of bookings goes through the vehicles fake.</summary>
internal sealed class FakeRentalRepository(FakeVehicleRepository vehicles) : IRentalRepository
{
    public List<Customer> Customers { get; } = [];

    public List<VehicleRentalSettings> Settings { get; } = [];

    public List<RentalBooking> Bookings { get; } = [];

    private bool OwnsVehicle(Guid vehicleId, Guid ownerId) => vehicles.Items.Any(v => v.Id == vehicleId && v.OwnerId == ownerId);

    public Task<Customer?> GetCustomerForOwnerAsync(Guid customerId, Guid ownerId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Customers.FirstOrDefault(c => c.Id == customerId && c.OwnerId == ownerId));

    public Task<IReadOnlyList<Customer>> ListCustomersAsync(Guid ownerId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Customer>>(Customers.Where(c => c.OwnerId == ownerId).ToList());

    public Task<VehicleRentalSettings?> GetSettingsAsync(Guid vehicleId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Settings.FirstOrDefault(s => s.VehicleId == vehicleId));

    public Task<RentalBooking?> GetBookingForOwnerAsync(Guid bookingId, Guid ownerId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Bookings.FirstOrDefault(b => b.Id == bookingId && OwnsVehicle(b.VehicleId, ownerId)));

    public Task<IReadOnlyList<RentalBooking>> ListBookingsForVehicleAsync(Guid vehicleId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<RentalBooking>>(Bookings.Where(b => b.VehicleId == vehicleId).ToList());

    public Task<IReadOnlyList<RentalBooking>> ListBookingsForOwnerAsync(
        Guid ownerId, Guid? vehicleId = null, Guid? customerId = null, DateOnly? from = null, DateOnly? to = null, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<RentalBooking>>(Bookings
            .Where(b => OwnsVehicle(b.VehicleId, ownerId)
                        && (vehicleId is null || b.VehicleId == vehicleId)
                        && (customerId is null || b.CustomerId == customerId)
                        && (from is null || b.EndDate > from)
                        && (to is null || b.StartDate < to))
            .ToList());

    public Task<bool> CustomerHasBookingsAsync(Guid customerId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Bookings.Any(b => b.CustomerId == customerId));

    public Task<IReadOnlyList<RentalBooking>> ListBlockingBookingsAsync(Guid vehicleId, DateOnly from, DateOnly to, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<RentalBooking>>(Bookings.Where(b => b.VehicleId == vehicleId && b.BlocksCalendar && b.Overlaps(from, to)).ToList());

    public void Add(Customer customer) => Customers.Add(customer);

    public void Add(VehicleRentalSettings settings) => Settings.Add(settings);

    public void Add(RentalBooking booking) => Bookings.Add(booking);

    public void Remove(Customer customer) => Customers.Remove(customer);
}

internal sealed class FakePdfGenerator : IPdfGenerator
{
    public byte[] Receipt(ReceiptModel model) => "%PDF-receipt"u8.ToArray();

    public byte[] Statement(StatementModel model) => "%PDF-statement"u8.ToArray();

    public List<object> Rendered { get; } = [];

    public byte[] RentalAgreement(RentalAgreementModel model)
    {
        Rendered.Add(model);
        return "%PDF-agreement"u8.ToArray();
    }

    public byte[] Passport(PassportPdfModel model)
    {
        Rendered.Add(model);
        return "%PDF-passport"u8.ToArray();
    }
}

internal sealed class FakeQrCodeGenerator : IQrCodeGenerator
{
    public byte[] Png(string text) => System.Text.Encoding.UTF8.GetBytes("QR:" + text);
}

internal sealed class FakeAppLinks : IAppLinks
{
    public string PassportUrl(string token) => $"https://piston.test/p/{token}";
}

internal sealed class FakePassportRepository(FakeVehicleRepository vehicles) : IPassportRepository
{
    public List<PassportShare> Items { get; } = [];

    public Task<PassportShare?> GetByTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.FirstOrDefault(p => p.TokenHash == tokenHash));

    public Task<PassportShare?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.FirstOrDefault(p => p.Id == id));

    public Task<IReadOnlyList<PassportShare>> ListForVehicleAsync(Guid vehicleId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<PassportShare>>(Items.Where(p => p.VehicleId == vehicleId).ToList());

    public Task<IReadOnlyList<PassportShare>> ListForOwnerAsync(Guid ownerId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<PassportShare>>(Items.Where(p => vehicles.Items.Any(v => v.Id == p.VehicleId && v.OwnerId == ownerId)).ToList());

    public void Add(PassportShare share) => Items.Add(share);
}
