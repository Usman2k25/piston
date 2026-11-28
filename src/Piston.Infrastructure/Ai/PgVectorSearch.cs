using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Pgvector;
using Pgvector.EntityFrameworkCore;
using Piston.Application.Ai;
using Piston.Domain.Knowledge;
using Piston.Infrastructure.Options;
using Piston.Infrastructure.Persistence;
using Piston.Infrastructure.Persistence.Configurations;

namespace Piston.Infrastructure.Ai;

/// <summary>
/// Retrieval for RAG in Postgres. With an embedding: nearest chunks by cosine distance (pgvector "&lt;=&gt;",
/// HNSW index). Without one (model missing), or when nothing is close enough: PostgreSQL full-text search.
/// The filter is the security boundary: global guides, or chunks whose OwnerId is the caller (and VehicleId
/// when a car is chosen). Nobody's records can reach another owner's prompt.
/// </summary>
public sealed class PgVectorSearch(PistonDbContext db, IOptions<AiOptions> options) : IVectorSearch
{
    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "the", "and", "for", "was", "were", "what", "when", "where", "which", "who", "how", "why", "did", "does", "do", "is", "are",
        "my", "our", "your", "this", "that", "with", "from", "have", "has", "had", "last", "about", "can", "should", "would", "will",
        "car", "tell", "much", "many", "any", "there", "been", "into", "than", "then",
    };

    public async Task<IReadOnlyList<KnowledgeHit>> SearchAsync(KnowledgeSearch search, CancellationToken cancellationToken = default)
    {
        var take = Math.Clamp(search.Take, 1, 20);
        if (search.Embedding is { Length: KnowledgeChunk.EmbeddingDimensions } embedding)
        {
            var hits = await VectorAsync(search, new Vector(embedding), take, cancellationToken);
            if (hits.Count > 0)
            {
                return hits;
            }
        }

        return await KeywordAsync(search, take, cancellationToken);
    }

    private IQueryable<Row> Allowed(KnowledgeSearch s)
    {
        var make = s.Make?.ToLower();
        return from c in db.KnowledgeChunks.AsNoTracking()
               join d in db.KnowledgeDocuments.AsNoTracking() on c.DocumentId equals d.Id
               where (s.IncludeGlobal && d.Scope == KnowledgeScope.Global && (make == null || d.Make == null || d.Make.ToLower() == make))
                     || (s.OwnerId != null && d.Scope == KnowledgeScope.Owner && c.OwnerId == s.OwnerId && (s.VehicleId == null || c.VehicleId == s.VehicleId))
               select new Row { Chunk = c, Document = d };
    }

    private async Task<IReadOnlyList<KnowledgeHit>> VectorAsync(KnowledgeSearch s, Vector query, int take, CancellationToken ct)
    {
        var max = options.Value.MaxCosineDistance;
        var rows = await Allowed(s)
            .Where(r => EF.Property<Vector?>(r.Chunk, KnowledgeChunkConfiguration.EmbeddingColumn) != null)
            .Select(r => new { r.Chunk, r.Document, Distance = EF.Property<Vector>(r.Chunk, KnowledgeChunkConfiguration.EmbeddingColumn).CosineDistance(query) })
            .Where(r => r.Distance < max)
            .OrderBy(r => r.Distance)
            .Take(take)
            .ToListAsync(ct);
        return rows.Select(r => Hit(r.Chunk, r.Document, 1 - r.Distance)).ToList();
    }

    private async Task<IReadOnlyList<KnowledgeHit>> KeywordAsync(KnowledgeSearch s, int take, CancellationToken ct)
    {
        var terms = s.Text
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(w => new string(w.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant())
            .Where(w => w.Length > 2 && !StopWords.Contains(w))
            .Distinct()
            .Take(12)
            .ToList();
        if (terms.Count == 0)
        {
            return [];
        }

        var query = string.Join(" | ", terms); // any word may match; ranking puts chunks with more matches first
        var rows = await Allowed(s)
            .Select(r => new
            {
                r.Chunk,
                r.Document,
                Rank = EF.Functions.ToTsVector("english", r.Document.Title + " " + r.Chunk.Content).Rank(EF.Functions.ToTsQuery("english", query)),
            })
            .Where(r => r.Rank > 0)
            .OrderByDescending(r => r.Rank)
            .Take(take)
            .ToListAsync(ct);
        return rows.Select(r => Hit(r.Chunk, r.Document, r.Rank)).ToList();
    }

    private static KnowledgeHit Hit(KnowledgeChunk c, KnowledgeDocument d, double score) =>
        new(c.Id, d.Id, d.Title, d.Scope, d.SourceType, d.SourceId, c.VehicleId ?? d.VehicleId, c.Content, c.PageNumber, Math.Round(score, 3));

    private sealed class Row
    {
        public required KnowledgeChunk Chunk { get; init; }

        public required KnowledgeDocument Document { get; init; }
    }
}
