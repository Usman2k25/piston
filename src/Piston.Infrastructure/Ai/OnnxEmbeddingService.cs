using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.Tokenizers;
using Piston.Application.Ai;
using Piston.Domain.Knowledge;
using Piston.Infrastructure.Options;

namespace Piston.Infrastructure.Ai;

/// <summary>
/// Sentence embeddings with the local all-MiniLM-L6-v2 model (ONNX, 384 numbers per text). Runs on the API's
/// CPU, so it is free, private and works offline; Groq has no embeddings API. Steps: WordPiece tokens
/// (Microsoft.ML.Tokenizers BertTokenizer with the model's vocab.txt) → ONNX Runtime → mean of the token
/// vectors (mean pooling) → scaled to length 1, so cosine distance in pgvector compares meanings.
/// If the model files are missing, <see cref="IsAvailable"/> is false and search falls back to full-text.
/// </summary>
public sealed class OnnxEmbeddingService : IEmbeddingService, IDisposable
{
    /// <summary>MiniLM was trained on up to 256 word pieces; longer text is cut (chunks are sized to fit roughly).</summary>
    public const int MaxTokens = 256;

    private readonly Lazy<Model?> _model;
    private readonly ILogger<OnnxEmbeddingService> _logger;

    public OnnxEmbeddingService(IOptions<AiOptions> options, IHostEnvironment environment, ILogger<OnnxEmbeddingService> logger)
    {
        _logger = logger;
        var folder = ResolveFolder(options.Value.EmbeddingModelPath, environment.ContentRootPath);
        _model = new Lazy<Model?>(() => Load(folder), LazyThreadSafetyMode.ExecutionAndPublication);
    }

    public bool IsAvailable => _model.Value is not null;

    public Task<float[]?> EmbedAsync(string text, CancellationToken cancellationToken = default)
    {
        if (_model.Value is not { } model || string.IsNullOrWhiteSpace(text))
        {
            return Task.FromResult<float[]?>(null);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<float[]?>(Embed(model, text));
    }

    public void Dispose()
    {
        if (_model.IsValueCreated)
        {
            _model.Value?.Session.Dispose();
        }
    }

    private static float[] Embed(Model model, string text)
    {
        var ids = model.Tokenizer.EncodeToIds(text).ToList(); // [CLS] ... [SEP]
        if (ids.Count > MaxTokens)
        {
            ids = [.. ids.Take(MaxTokens - 1), model.Tokenizer.SeparatorTokenId];
        }

        var length = ids.Count;
        long[] shape = [1, length];
        var inputIds = ids.Select(i => (long)i).ToArray();
        var mask = Enumerable.Repeat(1L, length).ToArray();
        var typeIds = new long[length];

        var inputs = new Dictionary<string, OrtValue>();
        try
        {
            foreach (var name in model.Session.InputNames)
            {
                var data = name switch
                {
                    "input_ids" => inputIds,
                    "attention_mask" => mask,
                    "token_type_ids" => typeIds,
                    _ => throw new InvalidOperationException($"Unexpected model input {name}."),
                };
                inputs[name] = OrtValue.CreateTensorValueFromMemory(data, shape);
            }

            using var runOptions = new RunOptions();
            using var outputs = model.Session.Run(runOptions, inputs, [model.Session.OutputNames[0]]);
            var output = outputs[0];
            var dims = output.GetTensorTypeAndShape().Shape;
            var values = output.GetTensorDataAsSpan<float>();
            var size = (int)dims[^1];
            var vector = new float[size];

            if (dims.Length == 2)
            {
                values[..size].CopyTo(vector); // already pooled (sentence_embedding)
            }
            else
            {
                for (var t = 0; t < length; t++)
                {
                    for (var d = 0; d < size; d++)
                    {
                        vector[d] += values[(t * size) + d];
                    }
                }

                for (var d = 0; d < size; d++)
                {
                    vector[d] /= length;
                }
            }

            var norm = MathF.Sqrt(vector.Sum(v => v * v));
            if (norm > 0)
            {
                for (var d = 0; d < size; d++)
                {
                    vector[d] /= norm;
                }
            }

            return vector;
        }
        finally
        {
            foreach (var value in inputs.Values)
            {
                value.Dispose();
            }
        }
    }

    private Model? Load(string? folder)
    {
        if (folder is null)
        {
            _logger.LogWarning("Embedding model not found; AI search uses PostgreSQL full-text search. Run scripts/download-model.ps1 to enable vector search.");
            return null;
        }

        try
        {
            var session = new InferenceSession(Path.Combine(folder, "model.onnx"));
            var tokenizer = BertTokenizer.Create(Path.Combine(folder, "vocab.txt"));
            var model = new Model(session, tokenizer);
            var probe = Embed(model, "probe");
            if (probe.Length != KnowledgeChunk.EmbeddingDimensions)
            {
                session.Dispose();
                _logger.LogError("Embedding model gives {Length} numbers, the database expects {Expected}", probe.Length, KnowledgeChunk.EmbeddingDimensions);
                return null;
            }

            _logger.LogInformation("Embedding model loaded from {Folder}", folder);
            return model;
        }
        catch (Exception ex) when (ex is OnnxRuntimeException or IOException or InvalidOperationException or ArgumentException)
        {
            _logger.LogError(ex, "Could not load the embedding model from {Folder}; using full-text search", folder);
            return null;
        }
    }

    /// <summary>
    /// The configured folder as given, or relative to the app, the content root, or any parent folder (so the
    /// repository's models/ folder is found from bin/ in development and in tests).
    /// </summary>
    private static string? ResolveFolder(string configured, string contentRoot)
    {
        static bool HasModel(string dir) => File.Exists(Path.Combine(dir, "model.onnx")) && File.Exists(Path.Combine(dir, "vocab.txt"));

        if (Path.IsPathRooted(configured))
        {
            return HasModel(configured) ? configured : null;
        }

        foreach (var start in new[] { AppContext.BaseDirectory, contentRoot })
        {
            for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
            {
                var candidate = Path.Combine(dir.FullName, configured);
                if (HasModel(candidate))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    private sealed record Model(InferenceSession Session, BertTokenizer Tokenizer);
}
