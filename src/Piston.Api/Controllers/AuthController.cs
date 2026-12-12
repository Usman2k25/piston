using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Piston.Api.Http;
using Piston.Application.Auth;
using Piston.Application.Common;
using Piston.Contracts.Auth;

namespace Piston.Api.Controllers;

/// <summary>Accounts and tokens. Only translates HTTP to handlers and back (no business logic here).</summary>
[ApiController]
[Route("api/auth")]
public sealed class AuthController : ControllerBase
{
    /// <summary>Create an Owner account. Returns tokens so the app is signed in straight away.</summary>
    [HttpPost("register")]
    [AllowAnonymous]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Register(
        RegisterRequest request,
        [FromServices] ICommandHandler<RegisterCommand, Result<AuthTokens>> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(request.ToCommand(), cancellationToken);
        return result.ToActionResult(this, tokens => Ok(tokens.ToResponse()));
    }

    /// <summary>Sign in with email and password.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Login(
        LoginRequest request,
        [FromServices] ICommandHandler<LoginCommand, Result<AuthTokens>> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(request.ToCommand(), cancellationToken);
        return result.ToActionResult(this, tokens => Ok(tokens.ToResponse()));
    }

    /// <summary>Swap a refresh token for a new pair. The old refresh token stops working.</summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Refresh(
        RefreshRequest request,
        [FromServices] ICommandHandler<RefreshCommand, Result<AuthTokens>> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new RefreshCommand(request.RefreshToken), cancellationToken);
        return result.ToActionResult(this, tokens => Ok(tokens.ToResponse()));
    }

    /// <summary>Sign out: the refresh token is revoked (the short-lived access token simply expires).</summary>
    [HttpPost("logout")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout(
        RefreshRequest request,
        [FromServices] ICommandHandler<LogoutCommand, Result> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new LogoutCommand(request.RefreshToken), cancellationToken);
        return result.ToActionResult(this);
    }

    /// <summary>Edit your own name, city and reseller flag.</summary>
    [HttpPut("me")]
    [Authorize]
    [ProducesResponseType<UserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> UpdateMe(
        UpdateProfileRequest request,
        [FromServices] ICommandHandler<UpdateProfileCommand, Result<UserProfile>> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new UpdateProfileCommand(request.DisplayName, request.City, request.IsReseller, request.Phone, request.Cnic, request.LicenceNo), cancellationToken);
        return result.ToActionResult(this, profile => Ok(profile.ToResponse()));
    }

    /// <summary>The signed-in user.</summary>
    [HttpGet("me")]
    [Authorize]
    [ProducesResponseType<UserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Me(
        [FromServices] IQueryHandler<GetMeQuery, Result<UserProfile>> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new GetMeQuery(), cancellationToken);
        return result.ToActionResult(this, profile => Ok(profile.ToResponse()));
    }
}
