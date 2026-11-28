using Microsoft.EntityFrameworkCore;
using Pgvector;
using Piston.Application.Ai;
using Piston.Domain.Ai;
using Piston.Domain.Knowledge;
using Piston.Infrastructure.Persistence.Configurations;

namespace Piston.Infrastructure.Persistence.Repositories;

public sealed class KnowledgeRepository(PistonDbContext db) : IKnowledgeRepository
{
    public Task<KnowledgeDocument?> GetAsync(Guid documentId, CancellationToken cancellationToken = default) =>
        db.KnowledgeDocuments.FirstOrDefaultAsync(d => d.Id == documentId, cancellationToken);

    public Task<KnowledgeDocument?> GetBySourceAsync(Guid ownerId, Guid sourceId, CancellationToken cancellationToken = default) =>
        db.KnowledgeDocuments.FirstOrDefaultAsync(d => d.OwnerId == ownerId && d.SourceId == sourceId, cancellationToken);

    public async Task<IReadOnlyList<(KnowledgeDocument Document, int Chunks)>> ListGlobalAsync(CancellationToken cancellationToken = default)
    {
        var rows = await db.KnowledgeDocuments.AsNoTracking()
            .Where(d => d.Scope == KnowledgeScope.Global)
            .OrderBy(d => d.Title)
            .Select(d => new { Document = d, Chunks = db.KnowledgeChunks.Count(c => c.DocumentId == d.Id) })
            .ToListAsync(cancellationToken);
        return rows.Select(r => (r.Document, r.Chunks)).ToList();
    }

    public void Add(KnowledgeDocument document) => db.KnowledgeDocuments.Add(document);

    public void AddChunk(KnowledgeChunk chunk, float[]? embedding)
    {
        var entry = db.KnowledgeChunks.Add(chunk);
        entry.Property<Vector?>(KnowledgeChunkConfiguration.EmbeddingColumn).CurrentValue = embedding is null ? null : new Vector(embedding);
    }

    public void Remove(KnowledgeDocument document) => db.KnowledgeDocuments.Remove(document);
}

public sealed class AiConversationRepository(PistonDbContext db) : IAiConversationRepository
{
    public Task<AiConversation?> GetForOwnerAsync(Guid conversationId, Guid ownerId, CancellationToken cancellationToken = default) =>
        db.AiConversations.Include(c => c.Messages).FirstOrDefaultAsync(c => c.Id == conversationId && c.OwnerId == ownerId, cancellationToken);

    public async Task<IReadOnlyList<AiConversation>> ListForOwnerAsync(Guid ownerId, int take, CancellationToken cancellationToken = default) =>
        await db.AiConversations.AsNoTracking()
            .Where(c => c.OwnerId == ownerId)
            .OrderByDescending(c => c.UpdatedAt)
            .Take(take)
            .ToListAsync(cancellationToken);

    public void Add(AiConversation conversation) => db.AiConversations.Add(conversation);
}
