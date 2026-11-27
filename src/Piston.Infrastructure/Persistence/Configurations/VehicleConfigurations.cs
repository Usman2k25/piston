using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Piston.Domain.Vehicles;
using Piston.Infrastructure.Identity;

namespace Piston.Infrastructure.Persistence.Configurations;

public sealed class VehicleConfiguration : IEntityTypeConfiguration<Vehicle>
{
    public void Configure(EntityTypeBuilder<Vehicle> builder)
    {
        builder.ToTable("Vehicles");
        builder.Property(v => v.Make).HasMaxLength(60).IsRequired();
        builder.Property(v => v.Model).HasMaxLength(60).IsRequired();
        builder.Property(v => v.Variant).HasMaxLength(60);
        builder.Property(v => v.RegistrationNo).HasMaxLength(20);
        builder.Property(v => v.Colour).HasMaxLength(40);
        builder.Property(v => v.PhotoKey).HasMaxLength(500);
        builder.Property(v => v.PurchasedFrom).HasMaxLength(200);
        builder.Property(v => v.SoldTo).HasMaxLength(200);

        // Every owner query filters by OwnerId, so it gets an index.
        builder.HasIndex(v => v.OwnerId);
        builder.HasOne<AppUser>().WithMany().HasForeignKey(v => v.OwnerId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class VehicleRentalSettingsConfiguration : IEntityTypeConfiguration<VehicleRentalSettings>
{
    public void Configure(EntityTypeBuilder<VehicleRentalSettings> builder)
    {
        builder.ToTable("VehicleRentalSettings");
        builder.Property(s => s.Terms).HasMaxLength(4000);
        builder.HasIndex(s => s.VehicleId).IsUnique(); // 1:1 with Vehicle
        builder.HasOne<Vehicle>().WithOne().HasForeignKey<VehicleRentalSettings>(s => s.VehicleId).OnDelete(DeleteBehavior.Cascade);
    }
}
