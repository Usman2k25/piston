using Microsoft.EntityFrameworkCore;
using Piston.Application.Common;
using Piston.Application.Rentals;
using Piston.Domain.Rentals;
using Piston.Domain.Vehicles;

namespace Piston.Infrastructure.Persistence.Repositories;

public sealed class PortalRepository(PistonDbContext db) : IPortalRepository
{
    private IQueryable<RentableCar> Rentable(Guid? vehicleId = null) =>
        from s in db.VehicleRentalSettings.AsNoTracking()
        join v in db.Vehicles.AsNoTracking() on s.VehicleId equals v.Id
        where s.IsActive && v.Status != VehicleStatus.Sold && (vehicleId == null || v.Id == vehicleId)
        select new RentableCar(v, s);

    public async Task<IReadOnlyList<RentableCar>> ListRentableAsync(CancellationToken cancellationToken = default) =>
        await Rentable().ToListAsync(cancellationToken);

    public Task<RentableCar?> GetRentableAsync(Guid vehicleId, CancellationToken cancellationToken = default) =>
        Rentable(vehicleId).FirstOrDefaultAsync(cancellationToken);

    public Task<Customer?> GetCustomerForUserAsync(Guid ownerId, Guid userId, CancellationToken cancellationToken = default) =>
        db.Customers.FirstOrDefaultAsync(c => c.OwnerId == ownerId && c.UserId == userId, cancellationToken);

    public Task<Customer?> GetCustomerAsync(Guid customerId, CancellationToken cancellationToken = default) =>
        db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == customerId, cancellationToken);

    public async Task<IReadOnlyList<RentalBooking>> ListBookingsForUserAsync(Guid userId, CancellationToken cancellationToken = default) =>
        await db.RentalBookings.AsNoTracking()
            .Include(b => b.Payments)
            .Where(b => db.Customers.Any(c => c.Id == b.CustomerId && c.UserId == userId))
            .OrderByDescending(b => b.StartDate)
            .ToListAsync(cancellationToken);

    public Task<RentalBooking?> GetBookingForUserAsync(Guid bookingId, Guid userId, CancellationToken cancellationToken = default) =>
        db.RentalBookings.Include(b => b.Payments)
            .Where(b => b.Id == bookingId && db.Customers.Any(c => c.Id == b.CustomerId && c.UserId == userId))
            .FirstOrDefaultAsync(cancellationToken);
}
