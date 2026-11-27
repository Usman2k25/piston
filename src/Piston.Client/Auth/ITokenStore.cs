using Piston.Contracts.Auth;

namespace Piston.Client.Auth;

/// <summary>The tokens a signed-in client keeps between app starts.</summary>
public sealed record StoredSession(
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAt,
    UserResponse User)
{
    public static StoredSession From(AuthResponse r) =>
        new(r.AccessToken, r.AccessTokenExpiresAt, r.RefreshToken, r.RefreshTokenExpiresAt, r.User);
}

/// <summary>
/// Where a platform keeps the session. Mobile: SecureStorage (Android Keystore / Windows DPAPI).
/// Web: browser localStorage. Each host registers its own implementation.
/// </summary>
public interface ITokenStore
{
    Task<StoredSession?> LoadAsync();

    Task SaveAsync(StoredSession session);

    Task ClearAsync();
}

/// <summary>Fallback when a host registers nothing (tests): forgets the session on restart.</summary>
public sealed class InMemoryTokenStore : ITokenStore
{
    private StoredSession? _session;

    public Task<StoredSession?> LoadAsync() => Task.FromResult(_session);

    public Task SaveAsync(StoredSession session)
    {
        _session = session;
        return Task.CompletedTask;
    }

    public Task ClearAsync()
    {
        _session = null;
        return Task.CompletedTask;
    }
}
