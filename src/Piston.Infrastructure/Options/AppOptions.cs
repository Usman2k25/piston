namespace Piston.Infrastructure.Options;

/// <summary>"App" section: where the web app (PWA) is reachable from outside, used in passport links and QR codes.</summary>
public sealed class AppOptions
{
    public const string SectionName = "App";

    /// <summary>For example https://piston.onrender.com. Empty = the address of the incoming request.</summary>
    public string PublicWebUrl { get; set; } = string.Empty;
}
