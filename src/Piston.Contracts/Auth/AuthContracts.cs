namespace Piston.Contracts.Auth;

public sealed record RegisterRequest(string Email, string Password, string DisplayName, string? City, bool IsReseller);

public sealed record LoginRequest(string Email, string Password);

public sealed record RefreshRequest(string RefreshToken);

public sealed record UpdateProfileRequest(string DisplayName, string? City, bool IsReseller);

public sealed record UserResponse(Guid Id, string Email, string DisplayName, string? City, bool IsReseller, IReadOnlyList<string> Roles);

/// <summary>Returned by register, login and refresh. Clients store both tokens securely.</summary>
public sealed record AuthResponse(
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAt,
    UserResponse User);
