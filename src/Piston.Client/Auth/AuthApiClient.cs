using Piston.Contracts.Auth;

namespace Piston.Client.Auth;

/// <summary>
/// Typed client for /api/auth. Registered without <see cref="AuthTokenHandler"/>: these calls
/// get tokens, so they must not need one (and refresh must not call itself).
/// </summary>
public sealed class AuthApiClient(HttpClient http) : PistonApiClient(http)
{
    public Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default) =>
        PostAsync<RegisterRequest, AuthResponse>("api/auth/register", request, cancellationToken);

    public Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default) =>
        PostAsync<LoginRequest, AuthResponse>("api/auth/login", request, cancellationToken);

    public Task<AuthResponse> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default) =>
        PostAsync<RefreshRequest, AuthResponse>("api/auth/refresh", new RefreshRequest(refreshToken), cancellationToken);

    public Task LogoutAsync(string refreshToken, CancellationToken cancellationToken = default) =>
        PostAsync("api/auth/logout", new RefreshRequest(refreshToken), cancellationToken);
}
