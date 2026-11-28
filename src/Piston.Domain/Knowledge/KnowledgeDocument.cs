using Piston.Domain.Common;

namespace Piston.Domain.Knowledge;

/// <summary>Global = admin's guides for everyone; Owner = one owner's own records and invoices.</summary>
public enum KnowledgeScope
{
    Global,
    Owner,
}

public enum KnowledgeSourceType
{
    Manual,
    Guide,
    Invoice,
    Record,
}

/// <summary>A text source the AI may quote: an owner manual, a guide, an invoice, or a record.</summary>
public sealed class KnowledgeDocument : Entity
{
    private KnowledgeDocument()
    {
        Title = null!;
    }

    public KnowledgeDocument(
        string title,
        KnowledgeScope scope,
        KnowledgeSourceType sourceType,
        Guid? ownerId = null,
        Guid? vehicleId = null,
        string? make = null,
        string? model = null,
        Guid? sourceId = null)
    {
        if (scope == KnowledgeScope.Owner && ownerId is null)
        {
            throw new DomainException("owner_required", "Owner knowledge needs an owner.");
        }

        Title = Guard.Required(title, "Title", 200);
        Scope = scope;
        SourceType = sourceType;
        OwnerId = scope == KnowledgeScope.Owner ? ownerId : null;
        VehicleId = vehicleId;
        Make = Guard.Optional(make, "Make", 60);
        Model = Guard.Optional(model, "Model", 60);
        SourceId = sourceId;
    }

    public string Title { get; private set; }

    public KnowledgeScope Scope { get; private set; }

    public Guid? OwnerId { get; private set; }

    public Guid? VehicleId { get; private set; }

    /// <summary>Optional: limits a global guide to one make (and model).</summary>
    public string? Make { get; private set; }

    public string? Model { get; private set; }

    public KnowledgeSourceType SourceType { get; private set; }

    /// <summary>
    /// What this text was made from: the record (fuel/service/expense) or the uploaded invoice document.
    /// Re-indexing a record replaces the document with the same source; null for admin guides.
    /// </summary>
    public Guid? SourceId { get; private set; }
}

/// <summary>
/// A searchable slice (a few hundred words) of a <see cref="KnowledgeDocument"/>. Its 384-number
/// embedding is stored by Infrastructure in a pgvector column; the Domain does not need to see it.
/// Owner/vehicle ids are copied here so vector search can filter without a join.
/// </summary>
public sealed class KnowledgeChunk : Entity
{
    public const int EmbeddingDimensions = 384;

    private KnowledgeChunk()
    {
        Content = null!;
    }

    public KnowledgeChunk(Guid documentId, Guid? ownerId, Guid? vehicleId, int chunkIndex, string content, int? pageNumber = null)
    {
        DocumentId = Guard.NotEmpty(documentId, "Document");
        OwnerId = ownerId;
        VehicleId = vehicleId;
        ChunkIndex = chunkIndex;
        Content = Guard.Required(content, "Content", 8000);
        PageNumber = pageNumber;
    }

    public Guid DocumentId { get; private set; }

    public Guid? OwnerId { get; private set; }

    public Guid? VehicleId { get; private set; }

    public int ChunkIndex { get; private set; }

    public string Content { get; private set; }

    public int? PageNumber { get; private set; }
}
