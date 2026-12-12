namespace Piston.Application.Auth;

/// <param name="AccountType">"Owner" (mechanic or car owner) or "Customer" (renter). Admins are never created here.</param>
public sealed record RegisterCommand(
    string Email,
    string Password,
    string DisplayName,
    string? City,
    bool IsReseller,
    string? Phone = null,
    string? Cnic = null,
    string? LicenceNo = null,
    string AccountType = "Owner");

public sealed record LoginCommand(string Email, string Password);

public sealed record RefreshCommand(string RefreshToken);

public sealed record LogoutCommand(string RefreshToken);

/// <summary>The signed-in user edits their own profile (email and password are not changed here).</summary>
public sealed record UpdateProfileCommand(string DisplayName, string? City, bool IsReseller, string? Phone = null, string? Cnic = null, string? LicenceNo = null);

/// <summary>The signed-in user as the Application layer sees it (no Identity types leak out).</summary>
public sealed record UserProfile(
    Guid Id,
    string Email,
    string DisplayName,
    string? City,
    bool IsReseller,
    IReadOnlyList<string> Roles,
    string? Phone = null,
    string? Cnic = null,
    string? LicenceNo = null);

/// <summary>Tokens issued after register, login or refresh.</summary>
public sealed record AuthTokens(string AccessToken, DateTimeOffset AccessTokenExpiresAt, string RefreshToken, DateTimeOffset RefreshTokenExpiresAt, UserProfile User);
