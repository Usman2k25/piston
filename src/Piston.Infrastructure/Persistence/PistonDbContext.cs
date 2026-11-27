using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Piston.Application.Common;
using Piston.Domain.Ai;
using Piston.Domain.Audit;
using Piston.Domain.Common;
using Piston.Domain.Documents;
using Piston.Domain.Jobs;
using Piston.Domain.Knowledge;
using Piston.Domain.Maintenance;
using Piston.Domain.Passports;
using Piston.Domain.Records;
using Piston.Domain.ReferenceData;
using Piston.Domain.Rentals;
using Piston.Domain.Sync;
using Piston.Domain.Vehicles;
using Piston.Infrastructure.Identity;

namespace Piston.Infrastructure.Persistence;

/// <summary>
/// The EF Core session for Supabase Postgres: Identity tables plus every Piston table.
/// It is also the Unit of Work: one SaveChangesAsync = one transaction for everything a handler changed.
/// Table details live in one IEntityTypeConfiguration class per entity (Configurations folder).
/// </summary>
public sealed class PistonDbContext(DbContextOptions<PistonDbContext> options)
    : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>(options), IUnitOfWork
{
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<Vehicle> Vehicles => Set<Vehicle>();

    public DbSet<VehicleRentalSettings> VehicleRentalSettings => Set<VehicleRentalSettings>();

    public DbSet<OdometerReading> OdometerReadings => Set<OdometerReading>();

    public DbSet<FuelEntry> FuelEntries => Set<FuelEntry>();

    public DbSet<ServiceRecord> ServiceRecords => Set<ServiceRecord>();

    public DbSet<ServiceItem> ServiceItems => Set<ServiceItem>();

    public DbSet<Expense> Expenses => Set<Expense>();

    public DbSet<Document> Documents => Set<Document>();

    public DbSet<MaintenanceSchedule> MaintenanceSchedules => Set<MaintenanceSchedule>();

    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<RentalBooking> RentalBookings => Set<RentalBooking>();

    public DbSet<RentalPayment> RentalPayments => Set<RentalPayment>();

    public DbSet<PassportShare> PassportShares => Set<PassportShare>();

    public DbSet<ProcessingJob> ProcessingJobs => Set<ProcessingJob>();

    public DbSet<KnowledgeDocument> KnowledgeDocuments => Set<KnowledgeDocument>();

    public DbSet<KnowledgeChunk> KnowledgeChunks => Set<KnowledgeChunk>();

    public DbSet<AiConversation> AiConversations => Set<AiConversation>();

    public DbSet<AiMessage> AiMessages => Set<AiMessage>();

    public DbSet<ProcessedOperation> ProcessedOperations => Set<ProcessedOperation>();

    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();

    public DbSet<VehicleMake> VehicleMakes => Set<VehicleMake>();

    public DbSet<VehicleModel> VehicleModels => Set<VehicleModel>();

    public DbSet<ServiceIntervalTemplate> ServiceIntervalTemplates => Set<ServiceIntervalTemplate>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder); // Identity tables first.
        builder.HasPostgresExtension("vector");
        builder.ApplyConfigurationsFromAssembly(typeof(PistonDbContext).Assembly);

        // Ids are created in C# (Entity constructor, UUID v7). Telling EF they are never generated makes
        // it treat a new child found in a collection (e.g. a service item added on edit) as an INSERT.
        foreach (var entity in builder.Model.GetEntityTypes().Where(t => typeof(Entity).IsAssignableFrom(t.ClrType)))
        {
            builder.Entity(entity.ClrType).Property(nameof(Entity.Id)).ValueGeneratedNever();
        }
    }

    /// <summary>Type-wide rules, so each entity configuration does not repeat them.</summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Money -> numeric(14,2) (up to PKR 999,999,999,999.99); Kilometres -> integer.
        configurationBuilder.Properties<Money>().HaveConversion<MoneyConverter>().HavePrecision(14, 2);
        configurationBuilder.Properties<Kilometres>().HaveConversion<KilometresConverter>();

        // Enums stored as readable text ("ForSale", not 2): safer to reorder, easy to read in Supabase.
        var enums = typeof(Entity).Assembly.GetTypes().Where(t => t.IsEnum);
        foreach (var enumType in enums)
        {
            configurationBuilder.Properties(enumType).HaveConversion<string>().HaveMaxLength(40);
        }
    }

    private sealed class MoneyConverter() : ValueConverter<Money, decimal>(m => m.Amount, v => new Money(v));

    private sealed class KilometresConverter() : ValueConverter<Kilometres, int>(k => k.Value, v => new Kilometres(v));
}
