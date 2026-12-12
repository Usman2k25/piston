namespace Piston.Infrastructure.Options;

/// <summary>Bound from the "Jwt" section. <see cref="Key"/> comes from user-secrets / env vars only.</summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "piston-api";

    public string Audience { get; set; } = "piston-clients";

    /// <summary>HMAC-SHA256 signing key, at least 32 characters.</summary>
    public string Key { get; set; } = string.Empty;

    public int AccessTokenMinutes { get; set; } = 60;

    public int RefreshTokenDays { get; set; } = 14;
}

/// <summary>Bound from "Seed". Admin login is created at start-up only if both values are set.</summary>
public sealed class SeedOptions
{
    public const string SectionName = "Seed";

    public string AdminEmail { get; set; } = string.Empty;

    public string AdminPassword { get; set; } = string.Empty;

    /// <summary>Create the demo account (3 cars, about 6 months of history) on start-up. Off by default.</summary>
    public bool DemoData { get; set; }

    public string DemoEmail { get; set; } = "demo@piston.local";

    public string DemoPassword { get; set; } = string.Empty;

    /// <summary>Delete the mock mechanic and customer accounts (and their data) first, then create them again.</summary>
    public bool ResetMock { get; set; }
}
