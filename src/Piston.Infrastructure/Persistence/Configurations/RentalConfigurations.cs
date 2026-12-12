using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Piston.Domain.Rentals;
using Piston.Domain.Vehicles;
using Piston.Infrastructure.Identity;

namespace Piston.Infrastructure.Persistence.Configurations;

public sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable("Customers");
        builder.Property(c => c.FullName).HasMaxLength(120).IsRequired();
        builder.Property(c => c.Phone).HasMaxLength(30).IsRequired();
        builder.Property(c => c.Cnic).HasMaxLength(20);
        builder.Property(c => c.LicenceNo).HasMaxLength(40);
        builder.Property(c => c.Notes).HasMaxLength(2000);
        builder.HasIndex(c => c.OwnerId);
        builder.HasIndex(c => new { c.OwnerId, c.UserId });
        builder.HasIndex(c => c.UserId);
        builder.HasOne<AppUser>().WithMany().HasForeignKey(c => c.UserId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<AppUser>().WithMany().HasForeignKey(c => c.OwnerId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class RentalBookingConfiguration : IEntityTypeConfiguration<RentalBooking>
{
    public void Configure(EntityTypeBuilder<RentalBooking> builder)
    {
        builder.ToTable("RentalBookings");
        builder.Property(b => b.ConditionOut).HasMaxLength(2000);
        builder.Property(b => b.ConditionIn).HasMaxLength(2000);

        // Overlap checks and the calendar query by car and date range.
        builder.HasIndex(b => new { b.VehicleId, b.StartDate, b.EndDate });
        builder.HasIndex(b => b.CustomerId);

        builder.HasOne<Vehicle>().WithMany().HasForeignKey(b => b.VehicleId).OnDelete(DeleteBehavior.Cascade);

        // A customer with bookings cannot be deleted (their rental history must stay).
        builder.HasOne<Customer>().WithMany().HasForeignKey(b => b.CustomerId).OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(b => b.Payments).WithOne().HasForeignKey(p => p.BookingId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(b => b.Payments).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

public sealed class RentalPaymentConfiguration : IEntityTypeConfiguration<RentalPayment>
{
    public void Configure(EntityTypeBuilder<RentalPayment> builder)
    {
        builder.ToTable("RentalPayments");
        builder.Property(p => p.Reference).HasMaxLength(100);
    }
}
