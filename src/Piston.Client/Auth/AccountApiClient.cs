using Piston.Contracts.Auth;

namespace Piston.Client.Auth;

/// <summary>Typed client for the signed-in user's own account (needs the bearer token, unlike <see cref="AuthApiClient"/>).</summary>
public sealed class AccountApiClient(HttpClient http) : PistonApiClient(http)
{
    public Task<UserResponse> GetMeAsync(CancellationToken ct = default) => GetAsync<UserResponse>("api/auth/me", ct);

    public Task<UserResponse> UpdateMeAsync(UpdateProfileRequest request, CancellationToken ct = default) =>
        PutAsync<UpdateProfileRequest, UserResponse>("api/auth/me", request, ct);
}
