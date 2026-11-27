namespace Piston.Infrastructure.Options;

/// <summary>Bound from the "Supabase" config section (values come from user-secrets / env vars).</summary>
public sealed class SupabaseOptions
{
    public const string SectionName = "Supabase";

    public string Url { get; set; } = string.Empty;

    /// <summary>service_role key: server only, never sent to clients.</summary>
    public string ServiceKey { get; set; } = string.Empty;

    public string PublishableKey { get; set; } = string.Empty;

    public string StorageBucket { get; set; } = "documents";
}
