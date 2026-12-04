using Microsoft.EntityFrameworkCore;
using Piston.Application.Common;
using Piston.Domain.Documents;
using Piston.Domain.Passports;
using Piston.Domain.Records;
using Piston.Domain.ReferenceData;
using Piston.Domain.Rentals;
using Piston.Domain.Vehicles;

namespace Piston.Infrastructure.Persistence.Repositories;

// EF Core implementations of the Application ports. They only load and track entities;
// saving is the Unit of Work's job (PistonDbContext.SaveChangesAsync), called once by the handler.

public sealed class VehicleRepository(PistonDbContext db) : IVehicleRepository
{
    public Task<Vehicle?> GetForOwnerAsync(Guid vehicleId, Guid ownerId, CancellationToken cancellationToken = default) =>
        db.Vehicles.FirstOrDefaultAsync(v => v.Id == vehicleId && v.OwnerId == ownerId, cancellationToken);

    public async Task<IReadOnlyList<Vehicle>> ListForOwnerAsync(Guid ownerId, CancellationToken cancellationToken = default) =>
        await db.Vehicles.AsNoTracking()
            .Where(v => v.OwnerId == ownerId)
            .OrderByDescending(v => v.CreatedAt)
            .ToListAsync(cancellationToken);

    public Task<Vehicle?> GetByIdAsync(Guid vehicleId, CancellationToken cancellationToken = default) =>
        db.Vehicles.AsNoTracking().FirstOrDefaultAsync(v => v.Id == vehicleId, cancellationToken);

    public void Add(Vehicle vehicle) => db.Vehicles.Add(vehicle);

    public void Remove(Vehicle vehicle) => db.Vehicles.Remove(vehicle);
}

public sealed class RecordRepository(PistonDbContext db) : IRecordRepository
{
    public Task<OdometerReading?> GetLatestOdometerAsync(Guid vehicleId, CancellationToken cancellationToken = default) =>
        db.OdometerReadings
            .Where(r => r.VehicleId == vehicleId)
            .OrderByDescending(r => r.RecordedAt)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<OdometerReading?> GetLatestOdometerBeforeAsync(Guid vehicleId, DateTimeOffset at, CancellationToken cancellationToken = default) =>
        db.OdometerReadings
            .Where(r => r.VehicleId == vehicleId && r.RecordedAt <= at)
            .OrderByDescending(r => r.RecordedAt)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<OdometerReading>> ListOdometerAsync(Guid vehicleId, CancellationToken cancellationToken = default) =>
        await db.OdometerReadings.AsNoTracking()
            .Where(r => r.VehicleId == vehicleId)
            .OrderBy(r => r.RecordedAt)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<OdometerReading>> ListOdometerForUpdateAsync(Guid vehicleId, CancellationToken cancellationToken = default) =>
        await db.OdometerReadings
            .Where(r => r.VehicleId == vehicleId)
            .OrderBy(r => r.RecordedAt)
            .ToListAsync(cancellationToken);

    public Task<OdometerReading?> GetOdometerAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.OdometerReadings.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task<IReadOnlyList<FuelEntry>> ListFuelAsync(Guid vehicleId, CancellationToken cancellationToken = default) =>
        await db.FuelEntries.AsNoTracking()
            .Where(f => f.VehicleId == vehicleId)
            .OrderBy(f => f.Date).ThenBy(f => f.OdometerKm)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ServiceRecord>> ListServicesAsync(Guid vehicleId, CancellationToken cancellationToken = default) =>
        await db.ServiceRecords.AsNoTracking()
            .Include(s => s.Items)
            .Where(s => s.VehicleId == vehicleId)
            .OrderBy(s => s.Date)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Expense>> ListExpensesAsync(Guid vehicleId, CancellationToken cancellationToken = default) =>
        await db.Expenses.AsNoTracking()
            .Where(e => e.VehicleId == vehicleId)
            .OrderBy(e => e.Date)
            .ToListAsync(cancellationToken);

    public Task<FuelEntry?> GetFuelAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.FuelEntries.FirstOrDefaultAsync(f => f.Id == id, cancellationToken);

    public Task<ServiceRecord?> GetServiceAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.ServiceRecords.Include(s => s.Items).FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

    public Task<Expense?> GetExpenseAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.Expenses.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public void Add(OdometerReading reading) => db.OdometerReadings.Add(reading);

    public void Add(FuelEntry entry) => db.FuelEntries.Add(entry);

    public void Add(ServiceRecord record) => db.ServiceRecords.Add(record);

    public void Add(Expense expense) => db.Expenses.Add(expense);

    public void Remove(OdometerReading reading) => db.OdometerReadings.Remove(reading);

    public void Remove(FuelEntry entry) => db.FuelEntries.Remove(entry);

    public void Remove(ServiceRecord record) => db.ServiceRecords.Remove(record);

    public void Remove(Expense expense) => db.Expenses.Remove(expense);
}

public sealed class RentalRepository(PistonDbContext db) : IRentalRepository
{
    public Task<Customer?> GetCustomerForOwnerAsync(Guid customerId, Guid ownerId, CancellationToken cancellationToken = default) =>
        db.Customers.FirstOrDefaultAsync(c => c.Id == customerId && c.OwnerId == ownerId, cancellationToken);

    public async Task<IReadOnlyList<Customer>> ListCustomersAsync(Guid ownerId, CancellationToken cancellationToken = default) =>
        await db.Customers.AsNoTracking()
            .Where(c => c.OwnerId == ownerId)
            .OrderBy(c => c.FullName)
            .ToListAsync(cancellationToken);

    public Task<VehicleRentalSettings?> GetSettingsAsync(Guid vehicleId, CancellationToken cancellationToken = default) =>
        db.VehicleRentalSettings.FirstOrDefaultAsync(s => s.VehicleId == vehicleId, cancellationToken);

    public Task<RentalBooking?> GetBookingForOwnerAsync(Guid bookingId, Guid ownerId, CancellationToken cancellationToken = default) =>
        db.RentalBookings
            .Include(b => b.Payments)
            .Where(b => b.Id == bookingId && db.Vehicles.Any(v => v.Id == b.VehicleId && v.OwnerId == ownerId))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<RentalBooking>> ListBookingsForVehicleAsync(Guid vehicleId, CancellationToken cancellationToken = default) =>
        await db.RentalBookings.AsNoTracking()
            .Include(b => b.Payments)
            .Where(b => b.VehicleId == vehicleId)
            .OrderByDescending(b => b.StartDate)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<RentalBooking>> ListBookingsForOwnerAsync(
        Guid ownerId, Guid? vehicleId = null, Guid? customerId = null, DateOnly? from = null, DateOnly? to = null, CancellationToken cancellationToken = default)
    {
        var query = db.RentalBookings.AsNoTracking()
            .Include(b => b.Payments)
            .Where(b => db.Vehicles.Any(v => v.Id == b.VehicleId && v.OwnerId == ownerId));
        if (vehicleId is { } car)
        {
            query = query.Where(b => b.VehicleId == car);
        }

        if (customerId is { } customer)
        {
            query = query.Where(b => b.CustomerId == customer);
        }

        if (from is { } start)
        {
            query = query.Where(b => b.EndDate > start);
        }

        if (to is { } end)
        {
            query = query.Where(b => b.StartDate < end);
        }

        return await query.OrderByDescending(b => b.StartDate).ThenByDescending(b => b.CreatedAt).ToListAsync(cancellationToken);
    }

    public Task<bool> CustomerHasBookingsAsync(Guid customerId, CancellationToken cancellationToken = default) =>
        db.RentalBookings.AnyAsync(b => b.CustomerId == customerId, cancellationToken);

    public async Task<IReadOnlyList<RentalBooking>> ListBlockingBookingsAsync(Guid vehicleId, DateOnly from, DateOnly to, CancellationToken cancellationToken = default) =>
        await db.RentalBookings.AsNoTracking()
            .Where(b => b.VehicleId == vehicleId
                        && (b.Status == BookingStatus.Confirmed || b.Status == BookingStatus.CheckedOut)
                        && b.StartDate < to && from < b.EndDate)
            .OrderBy(b => b.StartDate)
            .ToListAsync(cancellationToken);

    public void Add(Customer customer) => db.Customers.Add(customer);

    public void Add(VehicleRentalSettings settings) => db.VehicleRentalSettings.Add(settings);

    public void Add(RentalBooking booking) => db.RentalBookings.Add(booking);

    public void Remove(Customer customer) => db.Customers.Remove(customer);
}

public sealed class PassportRepository(PistonDbContext db) : IPassportRepository
{
    public Task<PassportShare?> GetByTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default) =>
        db.PassportShares.FirstOrDefaultAsync(p => p.TokenHash == tokenHash, cancellationToken);

    public Task<PassportShare?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.PassportShares.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public async Task<IReadOnlyList<PassportShare>> ListForVehicleAsync(Guid vehicleId, CancellationToken cancellationToken = default) =>
        await db.PassportShares.AsNoTracking()
            .Where(p => p.VehicleId == vehicleId)
            .OrderByDescending(p => p.CreatedAt)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<PassportShare>> ListForOwnerAsync(Guid ownerId, CancellationToken cancellationToken = default) =>
        await db.PassportShares.AsNoTracking()
            .Where(p => db.Vehicles.Any(v => v.Id == p.VehicleId && v.OwnerId == ownerId))
            .OrderByDescending(p => p.CreatedAt)
            .ToListAsync(cancellationToken);

    public void Add(PassportShare share) => db.PassportShares.Add(share);
}

public sealed class DocumentRepository(PistonDbContext db) : IDocumentRepository
{
    public Task<Document?> GetForOwnerAsync(Guid documentId, Guid ownerId, CancellationToken cancellationToken = default) =>
        db.Documents.FirstOrDefaultAsync(d => d.Id == documentId && d.OwnerId == ownerId, cancellationToken);

    public async Task<IReadOnlyList<Document>> ListForVehicleAsync(Guid vehicleId, CancellationToken cancellationToken = default) =>
        await db.Documents.AsNoTracking()
            .Where(d => d.VehicleId == vehicleId)
            .OrderByDescending(d => d.UploadedAt)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Document>> ListForRecordAsync(LinkedRecordType type, Guid recordId, CancellationToken cancellationToken = default) =>
        await db.Documents
            .Where(d => d.LinkedRecordType == type && d.LinkedRecordId == recordId)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, int>> CountByRecordAsync(Guid vehicleId, CancellationToken cancellationToken = default) =>
        await db.Documents.AsNoTracking()
            .Where(d => d.VehicleId == vehicleId && d.LinkedRecordId != null)
            .GroupBy(d => d.LinkedRecordId!.Value)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);

    public void Add(Document document) => db.Documents.Add(document);

    public void Remove(Document document) => db.Documents.Remove(document);
}

public sealed class ReferenceDataRepository(PistonDbContext db) : IReferenceDataRepository, Application.Admin.IReferenceDataEditor
{
    public Task<VehicleMake?> GetMakeAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.VehicleMakes.Include(m => m.Models).FirstOrDefaultAsync(m => m.Id == id, cancellationToken);

    public Task<bool> MakeNameTakenAsync(string name, Guid? exceptId, CancellationToken cancellationToken = default) =>
        db.VehicleMakes.AnyAsync(m => m.Name.ToLower() == name.ToLower() && m.Id != exceptId, cancellationToken);

    public Task<ServiceIntervalTemplate?> GetIntervalAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.ServiceIntervalTemplates.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

    public void Add(VehicleMake make) => db.VehicleMakes.Add(make);

    public void Remove(VehicleMake make) => db.VehicleMakes.Remove(make);

    public void Add(ServiceIntervalTemplate template) => db.ServiceIntervalTemplates.Add(template);

    public void Remove(ServiceIntervalTemplate template) => db.ServiceIntervalTemplates.Remove(template);

    public async Task<IReadOnlyList<VehicleMake>> ListMakesAsync(CancellationToken cancellationToken = default) =>
        await db.VehicleMakes.AsNoTracking()
            .Include(m => m.Models)
            .OrderBy(m => m.Name)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ServiceIntervalTemplate>> ListIntervalTemplatesAsync(CancellationToken cancellationToken = default) =>
        await db.ServiceIntervalTemplates.AsNoTracking()
            .OrderBy(t => t.Category).ThenBy(t => t.Title)
            .ToListAsync(cancellationToken);
}
