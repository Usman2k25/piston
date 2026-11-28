using Piston.Application.Ai;
using Piston.Domain.Ai;
using Piston.Domain.Knowledge;

namespace Piston.Application.Tests;

/// <summary>Knowledge documents and chunks in lists. Chunks remember whether they got an embedding.</summary>
internal sealed class FakeKnowledgeRepository : IKnowledgeRepository
{
    public List<KnowledgeDocument> Documents { get; } = [];

    public List<(KnowledgeChunk Chunk, float[]? Embedding)> Chunks { get; } = [];

    public Task<KnowledgeDocument?> GetAsync(Guid documentId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Documents.FirstOrDefault(d => d.Id == documentId));

    public Task<KnowledgeDocument?> GetBySourceAsync(Guid ownerId, Guid sourceId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Documents.FirstOrDefault(d => d.OwnerId == ownerId && d.SourceId == sourceId));

    public Task<IReadOnlyList<(KnowledgeDocument Document, int Chunks)>> ListGlobalAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<(KnowledgeDocument, int)>>(Documents.Where(d => d.Scope == KnowledgeScope.Global)
            .Select(d => (d, Chunks.Count(c => c.Chunk.DocumentId == d.Id))).ToList());

    public void Add(KnowledgeDocument document) => Documents.Add(document);

    public void AddChunk(KnowledgeChunk chunk, float[]? embedding) => Chunks.Add((chunk, embedding));

    /// <summary>Like the database cascade: the chunks go with the document.</summary>
    public void Remove(KnowledgeDocument document)
    {
        Documents.Remove(document);
        Chunks.RemoveAll(c => c.Chunk.DocumentId == document.Id);
    }

    /// <summary>Adds a document with one chunk per text, for search tests.</summary>
    public KnowledgeDocument Seed(string title, KnowledgeScope scope, Guid? owner, Guid? vehicle, params string[] texts)
    {
        var doc = new KnowledgeDocument(title, scope, scope == KnowledgeScope.Global ? KnowledgeSourceType.Guide : KnowledgeSourceType.Record, owner, vehicle);
        Add(doc);
        for (var i = 0; i < texts.Length; i++)
        {
            AddChunk(new KnowledgeChunk(doc.Id, doc.OwnerId, vehicle, i, texts[i]), null);
        }

        return doc;
    }
}

/// <summary>Embeddings switched on or off; vectors are a tiny fixed pattern (search is faked by word overlap).</summary>
internal sealed class FakeEmbeddingService(bool available = true) : IEmbeddingService
{
    public bool IsAvailable { get; set; } = available;

    public int Calls { get; private set; }

    public Task<float[]?> EmbedAsync(string text, CancellationToken cancellationToken = default)
    {
        Calls++;
        return Task.FromResult<float[]?>(IsAvailable ? new float[KnowledgeChunk.EmbeddingDimensions] : null);
    }
}

/// <summary>
/// Search by shared words over <see cref="FakeKnowledgeRepository"/>, with the same filter as the real
/// pgvector search (global, or the caller's own chunks). Records the last request so tests can check the filter.
/// </summary>
internal sealed class FakeVectorSearch(FakeKnowledgeRepository knowledge) : IVectorSearch
{
    public KnowledgeSearch? Last { get; private set; }

    public Task<IReadOnlyList<KnowledgeHit>> SearchAsync(KnowledgeSearch search, CancellationToken cancellationToken = default)
    {
        Last = search;
        var words = search.Text.ToLowerInvariant().Split([' ', '?', ',', '.'], StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length > 3).ToHashSet();
        var hits = knowledge.Chunks
            .Select(c => (c.Chunk, Doc: knowledge.Documents.First(d => d.Id == c.Chunk.DocumentId)))
            .Where(x => (search.IncludeGlobal && x.Doc.Scope == KnowledgeScope.Global)
                        || (search.OwnerId is not null && x.Chunk.OwnerId == search.OwnerId && (search.VehicleId is null || x.Chunk.VehicleId == search.VehicleId)))
            .Select(x => (x.Chunk, x.Doc, Score: words.Count(w => x.Chunk.Content.Contains(w, StringComparison.OrdinalIgnoreCase))))
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score)
            .Take(search.Take)
            .Select(x => new KnowledgeHit(x.Chunk.Id, x.Doc.Id, x.Doc.Title, x.Doc.Scope, x.Doc.SourceType, x.Doc.SourceId, x.Chunk.VehicleId, x.Chunk.Content, x.Chunk.PageNumber, x.Score))
            .ToList();
        return Task.FromResult<IReadOnlyList<KnowledgeHit>>(hits);
    }
}

/// <summary>
/// The model, faked: returns <see cref="Reply"/> (or what <see cref="Respond"/> builds), or throws when
/// <see cref="Fail"/> is set. Every request is kept so tests can read exactly what the model was shown.
/// </summary>
internal sealed class FakeAiChatService(bool enabled = true) : IAiChatService
{
    public bool IsEnabled { get; set; } = enabled;

    public string Reply { get; set; } = "Answer.";

    public Func<AiChatRequest, string>? Respond { get; set; }

    public bool Fail { get; set; }

    public List<AiChatRequest> Requests { get; } = [];

    /// <summary>Everything the model saw in the last call, as one string.</summary>
    public string LastPrompt => Requests.Count == 0 ? string.Empty
        : Requests[^1].SystemPrompt + "\n" + string.Join("\n", Requests[^1].Messages.Select(m => m.Content));

    public Task<string> CompleteAsync(AiChatRequest request, CancellationToken cancellationToken = default)
    {
        Requests.Add(request);
        if (Fail)
        {
            throw new AiUnavailableException("The AI is busy (free-tier rate limit). Try again in a minute.");
        }

        return Task.FromResult(Respond?.Invoke(request) ?? Reply);
    }
}

internal sealed class FakeAiConversationRepository : IAiConversationRepository
{
    public List<AiConversation> Items { get; } = [];

    public Task<AiConversation?> GetForOwnerAsync(Guid conversationId, Guid ownerId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.FirstOrDefault(c => c.Id == conversationId && c.OwnerId == ownerId));

    public Task<IReadOnlyList<AiConversation>> ListForOwnerAsync(Guid ownerId, int take, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<AiConversation>>(Items.Where(c => c.OwnerId == ownerId).OrderByDescending(c => c.UpdatedAt).Take(take).ToList());

    public void Add(AiConversation conversation) => Items.Add(conversation);
}

/// <summary>Reads "text" out of any file: the bytes are UTF-8 text.</summary>
internal sealed class FakeTextExtractor : IDocumentTextExtractor
{
    public bool CanRead(string contentType) => true;

    public Task<IReadOnlyList<string>> ExtractAsync(byte[] content, string contentType, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<string>>([System.Text.Encoding.UTF8.GetString(content)]);
}
