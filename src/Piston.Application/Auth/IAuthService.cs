using Piston.Application.Common;

namespace Piston.Application.Auth;

/// <summary>
/// Port for accounts and tokens. Implemented in Infrastructure with ASP.NET Core Identity + JWT,
/// so the Application layer never references Identity or token libraries.
/// </summary>
public interface IAuthService
{
    Task<Result<AuthTokens>> RegisterOwnerAsync(RegisterCommand command, CancellationToken cancellationToken = default);

    Task<Result<AuthTokens>> LoginAsync(LoginCommand command, CancellationToken cancellationToken = default);

    /// <summary>Swaps a valid refresh token for new tokens. The old refresh token stops working (rotation).</summary>
    Task<Result<AuthTokens>> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default);

    Task RevokeAsync(string refreshToken, CancellationToken cancellationToken = default);

    Task<Result<UserProfile>> GetProfileAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<Result<UserProfile>> UpdateProfileAsync(Guid userId, UpdateProfileCommand command, CancellationToken cancellationToken = default);
}
