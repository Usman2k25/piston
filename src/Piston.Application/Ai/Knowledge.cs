using System.Text;
using System.Text.RegularExpressions;
using Piston.Domain.Knowledge;

namespace Piston.Application.Ai;

/// <summary>A slice of a document ready to embed. <see cref="PageNumber"/> is set for PDFs.</summary>
public sealed record TextChunk(int Index, string Content, int? PageNumber);

/// <summary>
/// Splits long text into overlapping chunks for RAG. Size is counted in words (about 0.75 words per token):
/// ~500 tokens ≈ <see cref="DefaultMaxWords"/> words with ~50 tokens ≈ <see cref="DefaultOverlapWords"/> words of
/// overlap, so a sentence cut at a border still appears whole in one of the two chunks. Paragraphs are kept
/// together where they fit. Pure function: easy to unit test.
/// </summary>
public static partial class TextChunker
{
    public const int DefaultMaxWords = 380;
    public const int DefaultOverlapWords = 40;

    public static IReadOnlyList<TextChunk> Split(
        IReadOnlyList<string> pages, int maxWords = DefaultMaxWords, int overlapWords = DefaultOverlapWords)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxWords, 10);
        ArgumentOutOfRangeException.ThrowIfNegative(overlapWords);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(overlapWords, maxWords);

        var chunks = new List<TextChunk>();
        for (var p = 0; p < pages.Count; p++)
        {
            int? page = pages.Count > 1 ? p + 1 : null;
            var current = new List<string>();
            foreach (var paragraph in Paragraphs(pages[p]))
            {
                var words = Words(paragraph);
                if (current.Count > 0 && current.Count + words.Length > maxWords)
                {
                    Flush(chunks, current, page);
                    current = current.Count > overlapWords ? current[^overlapWords..] : [];
                }

                // A single paragraph longer than a chunk is cut by words.
                foreach (var word in words)
                {
                    if (current.Count >= maxWords)
                    {
                        Flush(chunks, current, page);
                        current = current[^overlapWords..];
                    }

                    current.Add(word);
                }

                current.Add("\n");
            }

            if (current.Any(w => w != "\n"))
            {
                Flush(chunks, current, page);
            }
        }

        return chunks;
    }

    /// <summary>Clean text: no control characters, single spaces, at most one blank line.</summary>
    public static string Normalise(string text)
    {
        var noControl = new string(text.Select(c => char.IsControl(c) && c is not '\n' ? ' ' : c).ToArray());
        return BlankLines().Replace(Spaces().Replace(noControl.Replace("\r", string.Empty), " "), "\n\n").Trim();
    }

    private static void Flush(List<TextChunk> chunks, List<string> words, int? page)
    {
        var text = new StringBuilder();
        foreach (var w in words)
        {
            text.Append(w == "\n" ? "\n" : (text.Length == 0 || text[^1] == '\n' ? w : " " + w));
        }

        var content = text.ToString().Trim();
        if (content.Length > 0 && (chunks.Count == 0 || chunks[^1].Content != content))
        {
            chunks.Add(new TextChunk(chunks.Count, content, page));
        }
    }

    private static IEnumerable<string> Paragraphs(string text) =>
        Normalise(text).Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static string[] Words(string paragraph) =>
        paragraph.Split([' ', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries);

    [GeneratedRegex("[ \\t]+")]
    private static partial Regex Spaces();

    [GeneratedRegex("\\n\\s*\\n+")]
    private static partial Regex BlankLines();
}

/// <summary>Stores a knowledge document with embedded chunks. Callers save (one transaction).</summary>
public sealed class KnowledgeIndexer(IKnowledgeRepository knowledge, IEmbeddingService embeddings)
{
    public async Task<int> AddAsync(KnowledgeDocument document, IReadOnlyList<TextChunk> chunks, CancellationToken cancellationToken)
    {
        knowledge.Add(document);
        foreach (var chunk in chunks)
        {
            var vector = embeddings.IsAvailable ? await embeddings.EmbedAsync(chunk.Content, cancellationToken) : null;
            knowledge.AddChunk(
                new KnowledgeChunk(document.Id, document.OwnerId, document.VehicleId, chunk.Index, chunk.Content, chunk.PageNumber),
                vector);
        }

        return chunks.Count;
    }

    /// <summary>Removes what was indexed from <paramref name="sourceId"/> before (an edited or deleted record).</summary>
    public async Task<bool> RemoveSourceAsync(Guid ownerId, Guid sourceId, CancellationToken cancellationToken)
    {
        var existing = await knowledge.GetBySourceAsync(ownerId, sourceId, cancellationToken);
        if (existing is null)
        {
            return false;
        }

        knowledge.Remove(existing);
        return true;
    }
}

/// <summary>Embeds the question (when the model is there) and runs the filtered search.</summary>
public sealed class KnowledgeRetriever(IEmbeddingService embeddings, IVectorSearch search)
{
    public async Task<IReadOnlyList<KnowledgeHit>> FindAsync(
        string question, Guid? ownerId, Guid? vehicleId, bool includeGlobal, string? make, int take, CancellationToken cancellationToken)
    {
        float[]? vector = null;
        if (embeddings.IsAvailable)
        {
            vector = await embeddings.EmbedAsync(question, cancellationToken);
        }

        return await search.SearchAsync(new KnowledgeSearch(question, vector, ownerId, vehicleId, includeGlobal, make, take), cancellationToken);
    }
}
