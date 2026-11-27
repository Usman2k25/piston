using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using Piston.Client.Auth;

namespace Piston.SharedUI.Auth;

/// <summary>
/// Tells Blazor who is signed in, so &lt;AuthorizeView&gt; and [Authorize] pages work in both hosts.
/// The user comes from <see cref="AuthSession"/> (the profile the API returned at sign-in); the API
/// still checks the real token on every call, so this is only for showing the right screens.
/// </summary>
public sealed class PistonAuthStateProvider : AuthenticationStateProvider, IDisposable
{
    private static readonly AuthenticationState Anonymous = new(new ClaimsPrincipal(new ClaimsIdentity()));

    private readonly AuthSession _session;

    public PistonAuthStateProvider(AuthSession session)
    {
        _session = session;
        _session.Changed += OnSessionChanged;
    }

    public override async Task<AuthenticationState> GetAuthenticationStateAsync()
    {
        await _session.EnsureLoadedAsync();
        var user = _session.User;
        if (user is null)
        {
            return Anonymous;
        }

        var claims = new List<Claim>
        {
            new("sub", user.Id.ToString()),
            new("name", user.DisplayName),
            new("email", user.Email),
        };
        claims.AddRange(user.Roles.Select(r => new Claim("role", r)));

        var identity = new ClaimsIdentity(claims, authenticationType: "piston", nameType: "name", roleType: "role");
        return new AuthenticationState(new ClaimsPrincipal(identity));
    }

    public void Dispose() => _session.Changed -= OnSessionChanged;

    private void OnSessionChanged() => NotifyAuthenticationStateChanged(GetAuthenticationStateAsync());
}
