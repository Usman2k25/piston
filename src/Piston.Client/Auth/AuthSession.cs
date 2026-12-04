using System.Net;
using Piston.Contracts.Auth;

namespace Piston.Client.Auth;

/// <summary>
/// The client's single source of truth for "who is signed in". Loads the saved session once,
/// signs in/out, and hands out a valid access token, refreshing it shortly before it expires.
/// A singleton, so the token handler and the UI share the same session.
/// </summary>
public sealed class AuthSession(AuthApiClient api, ITokenStore store, TimeProvider time)
{
    private static readonly TimeSpan RefreshEarly = TimeSpan.FromMinutes(1);

    private readonly SemaphoreSlim _gate = new(1, 1); // only one refresh at a time
    private StoredSession? _session;
    private bool _loaded;

    /// <summary>Raised after sign-in, sign-out or a failed refresh (the UI re-renders).</summary>
    public event Action? Changed;

    public UserResponse? User => _session?.User;

    public bool IsSignedIn => _session is not null;

    public async Task EnsureLoadedAsync()
    {
        if (_loaded)
        {
            return;
        }

        await _gate.WaitAsync();
        try
        {
            if (!_loaded)
            {
                _session = await store.LoadAsync();
                if (_session is not null && _session.RefreshTokenExpiresAt <= time.GetUtcNow())
                {
                    _session = null; // refresh token expired too: must sign in again
                    await store.ClearAsync();
                }

                _loaded = true;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task LoginAsync(string email, string password, CancellationToken cancellationToken = default) =>
        await SetAsync(await api.LoginAsync(new LoginRequest(email, password), cancellationToken));

    public async Task RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default) =>
        await SetAsync(await api.RegisterAsync(request, cancellationToken));

    public async Task LogoutAsync()
    {
        var refresh = _session?.RefreshToken;
        await ClearAsync();
        if (refresh is not null)
        {
            try
            {
                await api.LogoutAsync(refresh);
            }
            catch (HttpRequestException)
            {
                // Offline: the token is already forgotten locally and will expire on the server.
            }
        }
    }

    /// <summary>The profile was edited: keep the tokens, show the new name everywhere.</summary>
    public async Task UpdateUserAsync(UserResponse user)
    {
        if (_session is null)
        {
            return;
        }

        _session = _session with { User = user };
        await store.SaveAsync(_session);
        Changed?.Invoke();
    }

    /// <summary>An access token that is valid for at least another minute, or null if signed out.</summary>
    public async Task<string?> GetAccessTokenAsync(bool forceRefresh = false, CancellationToken cancellationToken = default)
    {
        await EnsureLoadedAsync();
        var current = _session;
        if (current is null)
        {
            return null;
        }

        if (!forceRefresh && current.AccessTokenExpiresAt - RefreshEarly > time.GetUtcNow())
        {
            return current.AccessToken;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            // Another caller may have refreshed while we waited.
            if (_session is null)
            {
                return null;
            }

            if (!ReferenceEquals(_session, current))
            {
                return _session.AccessToken;
            }

            try
            {
                var refreshed = await api.RefreshAsync(current.RefreshToken, cancellationToken);
                _session = StoredSession.From(refreshed);
                await store.SaveAsync(_session);
                return _session.AccessToken;
            }
            catch (ApiException ex) when (ex.StatusCode == HttpStatusCode.Unauthorized)
            {
                _session = null;
                await store.ClearAsync();
            }
        }
        finally
        {
            _gate.Release();
        }

        Changed?.Invoke();
        return null;
    }

    private async Task SetAsync(AuthResponse response)
    {
        _session = StoredSession.From(response);
        _loaded = true;
        await store.SaveAsync(_session);
        Changed?.Invoke();
    }

    private async Task ClearAsync()
    {
        _session = null;
        _loaded = true;
        await store.ClearAsync();
        Changed?.Invoke();
    }
}
