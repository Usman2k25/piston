using Piston.Domain.Ai;
using Piston.Domain.Knowledge;

namespace Piston.Application.Ai;

// Ports of the AI subsystem. Application decides WHAT to ask and checks every answer; Infrastructure
// decides HOW (Semantic Kernel + Groq, a local ONNX embedding model, pgvector, PdfPig). Tests replace all
// of them with fakes, and the app keeps working when IAiChatService says it is off.

public enum AiChatRole
{
    User,
    Assistant,
}

public sealed record AiChatTurn(AiChatRole Role, string Content);

/// <summary>A picture sent to the vision model (invoice photo).</summary>
public sealed record AiImage(byte[] Bytes, string ContentType);

/// <summary>Which configured model to use: the general chat model or the vision model (photos).</summary>
public enum AiModelKind
{
    Chat,
    Vision,
}

/// <param name="SystemPrompt">The rules for this feature (answer only from context, cite sources, ...).</param>
/// <param name="Messages">Earlier turns plus the new user message (last).</param>
/// <param name="Tools">C# functions the model may call for exact numbers (vehicle chat only).</param>
/// <param name="JsonOutput">Ask the model for one JSON object (invoice extraction).</param>
public sealed record AiChatRequest(
    string SystemPrompt,
    IReadOnlyList<AiChatTurn> Messages,
    VehicleDataTools? Tools = null,
    bool JsonOutput = false,
    AiImage? Image = null,
    AiModelKind Model = AiModelKind.Chat,
    int MaxTokens = 1200);

/// <summary>
/// Talks to the language model. <see cref="IsEnabled"/> is false when no key is configured or AI is switched
/// off; callers then fall back to plain facts. Throws <see cref="AiUnavailableException"/> when the model
/// cannot answer right now (rate limit, network, removed model).
/// </summary>
public interface IAiChatService
{
    bool IsEnabled { get; }

    Task<string> CompleteAsync(AiChatRequest request, CancellationToken cancellationToken = default);
}

/// <summary>The AI could not answer (no key, rate-limited, timed out). The message is safe to show.</summary>
public sealed class AiUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Turns text into a vector (384 numbers for MiniLM) so similar meanings are close together.</summary>
public interface IEmbeddingService
{
    /// <summary>False when the model file is missing: search then falls back to keyword (full-text) search.</summary>
    bool IsAvailable { get; }

    /// <summary>The vector, or null when embeddings are not available.</summary>
    Task<float[]?> EmbedAsync(string text, CancellationToken cancellationToken = default);
}

/// <summary>
/// Where the AI may look. Owner chunks are only ever returned for <see cref="OwnerId"/> (and <see cref="VehicleId"/>
/// when given); global chunks (admin guides) when <see cref="IncludeGlobal"/>. A null owner = global only (buyers).
/// </summary>
public sealed record KnowledgeSearch(
    string Text,
    float[]? Embedding,
    Guid? OwnerId,
    Guid? VehicleId,
    bool IncludeGlobal,
    string? Make,
    int Take = 6);

/// <summary>One chunk found by the search. <see cref="Score"/>: 1 = same meaning, 0 = unrelated.</summary>
public sealed record KnowledgeHit(
    Guid ChunkId,
    Guid DocumentId,
    string Title,
    KnowledgeScope Scope,
    KnowledgeSourceType SourceType,
    Guid? SourceId,
    Guid? VehicleId,
    string Content,
    int? PageNumber,
    double Score);

/// <summary>Nearest chunks by cosine distance (pgvector), or full-text ranking when there is no embedding.</summary>
public interface IVectorSearch
{
    Task<IReadOnlyList<KnowledgeHit>> SearchAsync(KnowledgeSearch search, CancellationToken cancellationToken = default);
}

/// <summary>
/// Reads the text out of a file. One implementation per kind (PDF with PdfPig, photo with the vision model,
/// plain text): a new file type is a new class (Open/Closed).
/// </summary>
public interface IDocumentTextExtractor
{
    bool CanRead(string contentType);

    /// <returns>Text per page (one entry for files without pages).</returns>
    Task<IReadOnlyList<string>> ExtractAsync(byte[] content, string contentType, CancellationToken cancellationToken = default);
}

/// <summary>Knowledge documents and their chunks (with embeddings) in Postgres.</summary>
public interface IKnowledgeRepository
{
    Task<KnowledgeDocument?> GetAsync(Guid documentId, CancellationToken cancellationToken = default);

    /// <summary>The owner's document made from one record or invoice (tracked), if it was indexed before.</summary>
    Task<KnowledgeDocument?> GetBySourceAsync(Guid ownerId, Guid sourceId, CancellationToken cancellationToken = default);

    /// <summary>Admin guides with how many chunks each has.</summary>
    Task<IReadOnlyList<(KnowledgeDocument Document, int Chunks)>> ListGlobalAsync(CancellationToken cancellationToken = default);

    void Add(KnowledgeDocument document);

    /// <param name="embedding">Null when embeddings are unavailable (keyword search still finds it).</param>
    void AddChunk(KnowledgeChunk chunk, float[]? embedding);

    /// <summary>Removes the document; its chunks go with it (cascade).</summary>
    void Remove(KnowledgeDocument document);
}

public interface IAiConversationRepository
{
    /// <summary>Tracked, with its messages, only if it belongs to the owner.</summary>
    Task<AiConversation?> GetForOwnerAsync(Guid conversationId, Guid ownerId, CancellationToken cancellationToken = default);

    /// <summary>Latest first, without messages.</summary>
    Task<IReadOnlyList<AiConversation>> ListForOwnerAsync(Guid ownerId, int take, CancellationToken cancellationToken = default);

    void Add(AiConversation conversation);
}
