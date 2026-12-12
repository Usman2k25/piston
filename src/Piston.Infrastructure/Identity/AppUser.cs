using Microsoft.AspNetCore.Identity;

namespace Piston.Infrastructure.Identity;

/// <summary>
/// A login account (Identity's AspNetUsers row) plus Piston's profile fields. Lives in
/// Infrastructure because it is an Identity type; the Application layer sees it as UserProfile.
/// </summary>
public sealed class AppUser : IdentityUser<Guid>
{
    public AppUser()
    {
        Id = Guid.CreateVersion7();
        SecurityStamp = Guid.NewGuid().ToString();
    }

    public string DisplayName { get; set; } = string.Empty;

    public string? City { get; set; }

    public bool IsReseller { get; set; }

    public string? Phone { get; set; }

    public string? Cnic { get; set; }

    public string? LicenceNo { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// A long-lived token that buys a new access token. Only its SHA-256 hash is stored. Each use
/// revokes it and issues a new one (rotation); using a revoked one revokes all the user's tokens.
/// </summary>
public sealed class RefreshToken
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid UserId { get; set; }

    public string TokenHash { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }

    public string? ReplacedByHash { get; set; }

    public bool IsActive(DateTimeOffset now) => RevokedAt is null && ExpiresAt > now;
}
