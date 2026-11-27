using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Piston.Domain.Records;
using Piston.Domain.Vehicles;

namespace Piston.Infrastructure.Persistence.Configurations;

public sealed class OdometerReadingConfiguration : IEntityTypeConfiguration<OdometerReading>
{
    public void Configure(EntityTypeBuilder<OdometerReading> builder)
    {
        builder.ToTable("OdometerReadings");
        builder.HasIndex(r => new { r.VehicleId, r.RecordedAt });
        builder.HasOne<Vehicle>().WithMany().HasForeignKey(r => r.VehicleId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class FuelEntryConfiguration : IEntityTypeConfiguration<FuelEntry>
{
    public void Configure(EntityTypeBuilder<FuelEntry> builder)
    {
        builder.ToTable("FuelEntries");
        builder.Property(f => f.Litres).HasPrecision(8, 2);
        builder.Property(f => f.Station).HasMaxLength(100);
        builder.HasIndex(f => new { f.VehicleId, f.Date });
        builder.HasOne<Vehicle>().WithMany().HasForeignKey(f => f.VehicleId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class ServiceRecordConfiguration : IEntityTypeConfiguration<ServiceRecord>
{
    public void Configure(EntityTypeBuilder<ServiceRecord> builder)
    {
        builder.ToTable("ServiceRecords");
        builder.Property(s => s.Title).HasMaxLength(120).IsRequired();
        builder.Property(s => s.Description).HasMaxLength(2000);
        builder.Property(s => s.Workshop).HasMaxLength(120);
        builder.HasIndex(s => new { s.VehicleId, s.Date });
        builder.HasOne<Vehicle>().WithMany().HasForeignKey(s => s.VehicleId).OnDelete(DeleteBehavior.Cascade);

        // Items are reached only through the record; EF fills the private _items list.
        builder.HasMany(s => s.Items).WithOne().HasForeignKey(i => i.ServiceRecordId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(s => s.Items).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

public sealed class ServiceItemConfiguration : IEntityTypeConfiguration<ServiceItem>
{
    public void Configure(EntityTypeBuilder<ServiceItem> builder)
    {
        builder.ToTable("ServiceItems");
        builder.Property(i => i.PartName).HasMaxLength(120).IsRequired();
        builder.Property(i => i.Brand).HasMaxLength(60);
        builder.Property(i => i.Quantity).HasPrecision(10, 2);
    }
}

public sealed class ExpenseConfiguration : IEntityTypeConfiguration<Expense>
{
    public void Configure(EntityTypeBuilder<Expense> builder)
    {
        builder.ToTable("Expenses");
        builder.Property(e => e.Description).HasMaxLength(500);
        builder.HasIndex(e => new { e.VehicleId, e.Date });
        builder.HasOne<Vehicle>().WithMany().HasForeignKey(e => e.VehicleId).OnDelete(DeleteBehavior.Cascade);
    }
}
