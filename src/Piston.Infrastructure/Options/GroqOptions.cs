namespace Piston.Infrastructure.Options;

/// <summary>Bound from the "Groq" config section. Model names are config so a removed model is a config change.</summary>
public sealed class GroqOptions
{
    public const string SectionName = "Groq";

    public string ApiKey { get; set; } = string.Empty;

    public string Endpoint { get; set; } = "https://api.groq.com/openai/v1";

    public string ChatModel { get; set; } = string.Empty;

    public string VisionModel { get; set; } = string.Empty;

    public string FallbackModel { get; set; } = string.Empty;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey);
}
