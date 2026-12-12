using Piston.Domain.Documents;
using Piston.Domain.Passports;
using Piston.Domain.Records;
using Piston.Domain.ReferenceData;
using Piston.Domain.Rentals;
using Piston.Domain.Vehicles;

namespace Piston.Application.Common;

// Ports for persistence. Small, feature-shaped interfaces (Interface Segregation): a handler asks only
// for the repository it needs. Every owner-facing read takes the ownerId, so "load by Id AND OwnerId"
// is built into the method signature and cannot be forgotten.

public interface IVehicleRepository
{
    Task<Vehicle?> GetForOwnerAsync(Guid vehicleId, Guid ownerId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Vehicle>> ListForOwnerAsync(Guid ownerId, CancellationToken cancellationToken = default);

    /// <summary>
    /// A car without an owner check. Only for the public passport, after its token has been verified;
    /// every owner-facing handler uses <see cref="GetForOwnerAsync"/>.
    /// </summary>
    Task<Vehicle?> GetByIdAsync(Guid vehicleId, CancellationToken cancellationToken = default);

    void Add(Vehicle vehicle);

    void Remove(Vehicle vehicle);
}

/// <summary>Odometer, fuel, service and expense records. Callers check vehicle ownership first.</summary>
public interface IRecordRepository
{
    Task<OdometerReading?> GetLatestOdometerAsync(Guid vehicleId, CancellationToken cancellationToken = default);

    /// <summary>The latest reading taken at or before <paramref name="at"/>: the "previous" one for a new reading at that moment.</summary>
    Task<OdometerReading?> GetLatestOdometerBeforeAsync(Guid vehicleId, DateTimeOffset at, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<OdometerReading>> ListOdometerAsync(Guid vehicleId, CancellationToken cancellationToken = default);

    /// <summary>Tracked, so the caller can re-flag the whole history after a correction.</summary>
    Task<IReadOnlyList<OdometerReading>> ListOdometerForUpdateAsync(Guid vehicleId, CancellationToken cancellationToken = default);

    /// <summary>Tracked. Caller checks that its car belongs to the owner.</summary>
    Task<OdometerReading?> GetOdometerAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<FuelEntry>> ListFuelAsync(Guid vehicleId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ServiceRecord>> ListServicesAsync(Guid vehicleId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Expense>> ListExpensesAsync(Guid vehicleId, CancellationToken cancellationToken = default);

    Task<FuelEntry?> GetFuelAsync(Guid id, CancellationToken cancellationToken = default);

    Task<ServiceRecord?> GetServiceAsync(Guid id, CancellationToken cancellationToken = default);

    Task<Expense?> GetExpenseAsync(Guid id, CancellationToken cancellationToken = default);

    void Add(OdometerReading reading);

    void Add(FuelEntry entry);

    void Add(ServiceRecord record);

    void Add(Expense expense);

    void Remove(OdometerReading reading);

    void Remove(FuelEntry entry);

    void Remove(ServiceRecord record);

    void Remove(Expense expense);
}

public interface IRentalRepository
{
    Task<Customer?> GetCustomerForOwnerAsync(Guid customerId, Guid ownerId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Customer>> ListCustomersAsync(Guid ownerId, CancellationToken cancellationToken = default);

    Task<VehicleRentalSettings?> GetSettingsAsync(Guid vehicleId, CancellationToken cancellationToken = default);

    /// <summary>A booking (with payments) only if its vehicle belongs to the owner.</summary>
    Task<RentalBooking?> GetBookingForOwnerAsync(Guid bookingId, Guid ownerId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<RentalBooking>> ListBookingsForVehicleAsync(Guid vehicleId, CancellationToken cancellationToken = default);

    /// <summary>The owner's bookings (with payments), optionally for one car, one customer and/or touching [from, to). Newest first.</summary>
    Task<IReadOnlyList<RentalBooking>> ListBookingsForOwnerAsync(
        Guid ownerId, Guid? vehicleId = null, Guid? customerId = null, DateOnly? from = null, DateOnly? to = null, CancellationToken cancellationToken = default);

    Task<bool> CustomerHasBookingsAsync(Guid customerId, CancellationToken cancellationToken = default);

    /// <summary>Confirmed/checked-out bookings of a car that touch [from, to): used for overlap checks and the calendar.</summary>
    Task<IReadOnlyList<RentalBooking>> ListBlockingBookingsAsync(Guid vehicleId, DateOnly from, DateOnly to, CancellationToken cancellationToken = default);

    void Add(Customer customer);

    void Add(VehicleRentalSettings settings);

    void Add(RentalBooking booking);

    void Remove(Customer customer);
}

public interface IPassportRepository
{
    Task<PassportShare?> GetByTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default);

    Task<PassportShare?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PassportShare>> ListForVehicleAsync(Guid vehicleId, CancellationToken cancellationToken = default);

    /// <summary>Every share of every car the owner has, newest first.</summary>
    Task<IReadOnlyList<PassportShare>> ListForOwnerAsync(Guid ownerId, CancellationToken cancellationToken = default);

    void Add(PassportShare share);
}

/// <summary>Admin-managed pick lists (makes/models) and suggested service intervals.</summary>
public interface IReferenceDataRepository
{
    Task<IReadOnlyList<VehicleMake>> ListMakesAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ServiceIntervalTemplate>> ListIntervalTemplatesAsync(CancellationToken cancellationToken = default);
}

/// <summary>Metadata rows of uploaded files. The bytes are behind <see cref="IFileStorage"/>.</summary>
public interface IDocumentRepository
{
    Task<Document?> GetForOwnerAsync(Guid documentId, Guid ownerId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Document>> ListForVehicleAsync(Guid vehicleId, CancellationToken cancellationToken = default);

    /// <summary>Tracked, so the caller can unlink them when the record is deleted.</summary>
    Task<IReadOnlyList<Document>> ListForRecordAsync(LinkedRecordType type, Guid recordId, CancellationToken cancellationToken = default);

    /// <summary>Documents attached to each record of a car (record id → count): drives the evidence label.</summary>
    Task<IReadOnlyDictionary<Guid, int>> CountByRecordAsync(Guid vehicleId, CancellationToken cancellationToken = default);

    void Add(Document document);

    void Remove(Document document);
}

/// <summary>Per-car service intervals (MaintenanceSchedules). Only owner-confirmed ones drive reminders.</summary>
public interface IMaintenanceRepository
{
    /// <summary>Confirmed schedules of every car the owner has.</summary>
    Task<IReadOnlyList<Domain.Maintenance.MaintenanceSchedule>> ListConfirmedForOwnerAsync(Guid ownerId, CancellationToken cancellationToken = default);

    /// <summary>All schedules of one car, confirmed and suggested. Caller checks ownership of the car.</summary>
    Task<IReadOnlyList<Domain.Maintenance.MaintenanceSchedule>> ListForVehicleAsync(Guid vehicleId, CancellationToken cancellationToken = default);

    /// <summary>Tracked. Caller checks that its car belongs to the owner.</summary>
    Task<Domain.Maintenance.MaintenanceSchedule?> GetAsync(Guid scheduleId, CancellationToken cancellationToken = default);

    void Add(Domain.Maintenance.MaintenanceSchedule schedule);

    void Remove(Domain.Maintenance.MaintenanceSchedule schedule);
}

/// <summary>Reads for the customer portal: cars open for rent (any owner) and the signed-in customer's own bookings.</summary>
public interface IPortalRepository
{
    Task<IReadOnlyList<Piston.Application.Rentals.RentableCar>> ListRentableAsync(CancellationToken cancellationToken = default);

    Task<Piston.Application.Rentals.RentableCar?> GetRentableAsync(Guid vehicleId, CancellationToken cancellationToken = default);

    Task<Piston.Domain.Rentals.Customer?> GetCustomerForUserAsync(Guid ownerId, Guid userId, CancellationToken cancellationToken = default);

    Task<Piston.Domain.Rentals.Customer?> GetCustomerAsync(Guid customerId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Piston.Domain.Rentals.RentalBooking>> ListBookingsForUserAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>A booking (tracked, with payments) only if it belongs to one of the user's customer records.</summary>
    Task<Piston.Domain.Rentals.RentalBooking?> GetBookingForUserAsync(Guid bookingId, Guid userId, CancellationToken cancellationToken = default);
}
