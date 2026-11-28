using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Pgvector;
using Piston.Domain.Ai;
using Piston.Domain.Audit;
using Piston.Domain.Documents;
using Piston.Domain.Jobs;
using Piston.Domain.Knowledge;
using Piston.Domain.Maintenance;
using Piston.Domain.Passports;
using Piston.Domain.ReferenceData;
using Piston.Domain.Sync;
using Piston.Domain.Vehicles;
using Piston.Infrastructure.Identity;

namespace Piston.Infrastructure.Persistence.Configurations;

public sealed class DocumentConfiguration : IEntityTypeConfiguration<Document>
{
    public void Configure(EntityTypeBuilder<Document> builder)
    {
        builder.ToTable("Documents");
        builder.Property(d => d.FileName).HasMaxLength(255).IsRequired();
        builder.Property(d => d.ContentType).HasMaxLength(100).IsRequired();
        builder.Property(d => d.StorageKey).HasMaxLength(500).IsRequired();
        builder.HasIndex(d => d.OwnerId);
        builder.HasIndex(d => new { d.LinkedRecordType, d.LinkedRecordId });
        builder.HasOne<AppUser>().WithMany().HasForeignKey(d => d.OwnerId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Vehicle>().WithMany().HasForeignKey(d => d.VehicleId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class MaintenanceScheduleConfiguration : IEntityTypeConfiguration<MaintenanceSchedule>
{
    public void Configure(EntityTypeBuilder<MaintenanceSchedule> builder)
    {
        builder.ToTable("MaintenanceSchedules");
        builder.Property(m => m.Title).HasMaxLength(120).IsRequired();
        builder.HasIndex(m => m.VehicleId);
        builder.HasOne<Vehicle>().WithMany().HasForeignKey(m => m.VehicleId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class PassportShareConfiguration : IEntityTypeConfiguration<PassportShare>
{
    public void Configure(EntityTypeBuilder<PassportShare> builder)
    {
        builder.ToTable("PassportShares");
        builder.Property(p => p.TokenHash).HasMaxLength(128).IsRequired();
        builder.HasIndex(p => p.TokenHash).IsUnique(); // public lookup by token
        builder.HasIndex(p => p.VehicleId);

        // Stored as jsonb arrays: ["Profile","ServiceHistory"] and ["<document id>", ...].
        builder.Property(p => p.IncludedSections).HasColumnType("jsonb").HasConversion(
            JsonColumn.Converter<List<PassportSection>>(), JsonColumn.Comparer<PassportSection>());
        builder.Property(p => p.IncludedDocumentIds).HasColumnType("jsonb").HasConversion(
            JsonColumn.Converter<List<Guid>>(), JsonColumn.Comparer<Guid>());

        builder.HasOne<Vehicle>().WithMany().HasForeignKey(p => p.VehicleId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class ProcessingJobConfiguration : IEntityTypeConfiguration<ProcessingJob>
{
    public void Configure(EntityTypeBuilder<ProcessingJob> builder)
    {
        builder.ToTable("ProcessingJobs");
        builder.Property(j => j.PayloadJson).HasColumnType("jsonb").IsRequired();
        builder.Property(j => j.ResultJson).HasColumnType("jsonb");
        builder.Property(j => j.Error).HasMaxLength(2000);
        builder.HasIndex(j => j.Status); // the worker picks up Queued jobs after a restart
        builder.HasIndex(j => j.OwnerId);
        builder.HasOne<AppUser>().WithMany().HasForeignKey(j => j.OwnerId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class KnowledgeDocumentConfiguration : IEntityTypeConfiguration<KnowledgeDocument>
{
    public void Configure(EntityTypeBuilder<KnowledgeDocument> builder)
    {
        builder.ToTable("KnowledgeDocuments");
        builder.Property(k => k.Title).HasMaxLength(200).IsRequired();
        builder.Property(k => k.Make).HasMaxLength(60);
        builder.Property(k => k.Model).HasMaxLength(60);
        builder.HasIndex(k => new { k.OwnerId, k.SourceId }); // "the chunk of this record" when it is re-indexed
        builder.HasOne<AppUser>().WithMany().HasForeignKey(k => k.OwnerId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Vehicle>().WithMany().HasForeignKey(k => k.VehicleId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class KnowledgeChunkConfiguration : IEntityTypeConfiguration<KnowledgeChunk>
{
    /// <summary>Name of the pgvector column. Shadow property: Domain does not reference pgvector.</summary>
    public const string EmbeddingColumn = "Embedding";

    public void Configure(EntityTypeBuilder<KnowledgeChunk> builder)
    {
        builder.ToTable("KnowledgeChunks");
        builder.Property(c => c.Content).IsRequired();
        builder.Property<Vector?>(EmbeddingColumn).HasColumnType($"vector({KnowledgeChunk.EmbeddingDimensions})");

        // HNSW index with cosine distance: fast "nearest chunks" search for RAG.
        builder.HasIndex(EmbeddingColumn).HasMethod("hnsw").HasOperators("vector_cosine_ops");
        builder.HasIndex(c => new { c.OwnerId, c.VehicleId });
        builder.HasIndex(c => new { c.DocumentId, c.ChunkIndex }).IsUnique();
        builder.HasOne<KnowledgeDocument>().WithMany().HasForeignKey(c => c.DocumentId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class AiConversationConfiguration : IEntityTypeConfiguration<AiConversation>
{
    public void Configure(EntityTypeBuilder<AiConversation> builder)
    {
        builder.ToTable("AiConversations");
        builder.Property(c => c.Title).HasMaxLength(200).IsRequired();
        builder.HasIndex(c => c.OwnerId);
        builder.HasOne<AppUser>().WithMany().HasForeignKey(c => c.OwnerId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Vehicle>().WithMany().HasForeignKey(c => c.VehicleId).OnDelete(DeleteBehavior.SetNull);
        builder.HasMany(c => c.Messages).WithOne().HasForeignKey(m => m.ConversationId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(c => c.Messages).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

public sealed class AiMessageConfiguration : IEntityTypeConfiguration<AiMessage>
{
    public void Configure(EntityTypeBuilder<AiMessage> builder)
    {
        builder.ToTable("AiMessages");
        builder.Property(m => m.Content).IsRequired();
        builder.Property(m => m.SourcesJson).HasColumnType("jsonb");
    }
}

public sealed class ProcessedOperationConfiguration : IEntityTypeConfiguration<ProcessedOperation>
{
    public void Configure(EntityTypeBuilder<ProcessedOperation> builder)
    {
        builder.ToTable("ProcessedOperations");
        builder.HasIndex(p => p.ClientOperationId).IsUnique(); // the idempotency guarantee
        builder.HasOne<AppUser>().WithMany().HasForeignKey(p => p.OwnerId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class AuditEventConfiguration : IEntityTypeConfiguration<AuditEvent>
{
    public void Configure(EntityTypeBuilder<AuditEvent> builder)
    {
        builder.ToTable("AuditEvents");
        builder.Property(a => a.EntityType).HasMaxLength(60).IsRequired();
        builder.Property(a => a.Action).HasMaxLength(60).IsRequired();
        builder.HasIndex(a => new { a.UserId, a.CreatedAt });
        builder.HasIndex(a => a.VehicleId);

        // No foreign keys on purpose: the audit trail must survive deletes.
    }
}

public sealed class VehicleMakeConfiguration : IEntityTypeConfiguration<VehicleMake>
{
    public void Configure(EntityTypeBuilder<VehicleMake> builder)
    {
        builder.ToTable("VehicleMakes");
        builder.Property(m => m.Name).HasMaxLength(60).IsRequired();
        builder.HasIndex(m => m.Name).IsUnique();
        builder.HasMany(m => m.Models).WithOne().HasForeignKey(m => m.MakeId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(m => m.Models).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

public sealed class VehicleModelConfiguration : IEntityTypeConfiguration<VehicleModel>
{
    public void Configure(EntityTypeBuilder<VehicleModel> builder)
    {
        builder.ToTable("VehicleModels");
        builder.Property(m => m.Name).HasMaxLength(60).IsRequired();
        builder.HasIndex(m => new { m.MakeId, m.Name }).IsUnique();
    }
}

public sealed class ServiceIntervalTemplateConfiguration : IEntityTypeConfiguration<ServiceIntervalTemplate>
{
    public void Configure(EntityTypeBuilder<ServiceIntervalTemplate> builder)
    {
        builder.ToTable("ServiceIntervalTemplates");
        builder.Property(t => t.Title).HasMaxLength(120).IsRequired();
    }
}
