namespace Piston.Contracts.Auth;

/// <param name="AccountType">"Owner" (mechanic or car owner) or "Customer" (renter).</param>
public sealed record RegisterRequest(
    string Email,
    string Password,
    string DisplayName,
    string? City,
    bool IsReseller,
    string? Phone = null,
    string? Cnic = null,
    string? LicenceNo = null,
    string AccountType = "Owner");

public sealed record LoginRequest(string Email, string Password);

public sealed record RefreshRequest(string RefreshToken);

public sealed record UpdateProfileRequest(string DisplayName, string? City, bool IsReseller, string? Phone = null, string? Cnic = null, string? LicenceNo = null);

public sealed record UserResponse(
    Guid Id,
    string Email,
    string DisplayName,
    string? City,
    bool IsReseller,
    IReadOnlyList<string> Roles,
    string? Phone = null,
    string? Cnic = null,
    string? LicenceNo = null);

/// <summary>Returned by register, login and refresh. Clients store both tokens securely.</summary>
public sealed record AuthResponse(
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAt,
    UserResponse User);
