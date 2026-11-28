namespace Piston.Infrastructure.Options;

/// <summary>Bound from the "Ai" config section.</summary>
public sealed class AiOptions
{
    public const string SectionName = "Ai";

    /// <summary>Master switch: false = the app runs without any model call (demo of "works with AI off").</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Folder with model.onnx + vocab.txt of all-MiniLM-L6-v2 (scripts/download-model.ps1 fills it).</summary>
    public string EmbeddingModelPath { get; set; } = "models/all-MiniLM-L6-v2";

    /// <summary>How long one model call may take before the user gets "try again".</summary>
    public int TimeoutSeconds { get; set; } = 60;

    /// <summary>Chunks further away than this (cosine distance, 0–2) are not shown as sources.</summary>
    public double MaxCosineDistance { get; set; } = 0.75;
}
