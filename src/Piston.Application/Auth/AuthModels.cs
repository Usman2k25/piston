namespace Piston.Application.Auth;

public sealed record RegisterCommand(string Email, string Password, string DisplayName, string? City, bool IsReseller);

public sealed record LoginCommand(string Email, string Password);

public sealed record RefreshCommand(string RefreshToken);

public sealed record LogoutCommand(string RefreshToken);

/// <summary>The signed-in user edits their own profile (email and password are not changed here).</summary>
public sealed record UpdateProfileCommand(string DisplayName, string? City, bool IsReseller);

/// <summary>The signed-in user as the Application layer sees it (no Identity types leak out).</summary>
public sealed record UserProfile(Guid Id, string Email, string DisplayName, string? City, bool IsReseller, IReadOnlyList<string> Roles);

/// <summary>Tokens issued after register, login or refresh.</summary>
public sealed record AuthTokens(string AccessToken, DateTimeOffset AccessTokenExpiresAt, string RefreshToken, DateTimeOffset RefreshTokenExpiresAt, UserProfile User);
