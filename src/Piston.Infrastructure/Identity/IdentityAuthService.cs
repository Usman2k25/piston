using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Piston.Application.Auth;
using Piston.Application.Common;
using Piston.Domain.Users;
using Piston.Infrastructure.Persistence;

namespace Piston.Infrastructure.Identity;

/// <summary>
/// <see cref="IAuthService"/> on top of ASP.NET Core Identity (password hashing, lockout, roles)
/// and <see cref="JwtTokenService"/>. Users, roles and refresh tokens live in our own Postgres.
/// </summary>
public sealed class IdentityAuthService(
    UserManager<AppUser> users,
    PistonDbContext db,
    JwtTokenService tokens,
    IClock clock) : IAuthService
{
    // One message for "no such email" and "wrong password", so emails cannot be probed.
    private static readonly Error BadCredentials = Error.Unauthorized("Email or password is incorrect.");

    public async Task<Result<AuthTokens>> RegisterOwnerAsync(RegisterCommand command, CancellationToken cancellationToken = default)
    {
        if (await users.FindByEmailAsync(command.Email) is not null)
        {
            return Error.Conflict("email_taken", "An account with this email already exists.");
        }

        var user = new AppUser
        {
            UserName = command.Email.Trim(),
            Email = command.Email.Trim(),
            DisplayName = command.DisplayName.Trim(),
            City = string.IsNullOrWhiteSpace(command.City) ? null : command.City.Trim(),
            IsReseller = command.IsReseller && command.AccountType != "Customer",
            Phone = PkFormats.NormalisePhone(command.Phone),
            Cnic = PkFormats.NormaliseCnic(command.Cnic),
            LicenceNo = string.IsNullOrWhiteSpace(command.LicenceNo) ? null : command.LicenceNo.Trim().ToUpperInvariant(),
            CreatedAt = clock.UtcNow,
        };

        var created = await users.CreateAsync(user, command.Password);
        if (!created.Succeeded)
        {
            return ToValidationError(created);
        }

        await users.AddToRoleAsync(user, command.AccountType == "Customer" ? Roles.Customer : Roles.Owner);
        return await IssueTokensAsync(user, cancellationToken);
    }

    public async Task<Result<AuthTokens>> LoginAsync(LoginCommand command, CancellationToken cancellationToken = default)
    {
        var user = await users.FindByEmailAsync(command.Email.Trim());
        if (user is null)
        {
            return BadCredentials;
        }

        if (await users.IsLockedOutAsync(user))
        {
            return Error.Unauthorized("Too many failed attempts. Try again in a few minutes.");
        }

        if (!await users.CheckPasswordAsync(user, command.Password))
        {
            await users.AccessFailedAsync(user); // counts towards lockout
            return BadCredentials;
        }

        await users.ResetAccessFailedCountAsync(user);
        return await IssueTokensAsync(user, cancellationToken);
    }

    public async Task<Result<AuthTokens>> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default)
    {
        var now = clock.UtcNow;
        var hash = JwtTokenService.Hash(refreshToken);
        var stored = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, cancellationToken);
        if (stored is null)
        {
            return Error.Unauthorized();
        }

        if (stored.RevokedAt is not null)
        {
            // A revoked token was used again: it may have been stolen. Sign the user out everywhere.
            await RevokeAllAsync(stored.UserId, now, cancellationToken);
            return Error.Unauthorized();
        }

        if (stored.ExpiresAt <= now)
        {
            return Error.Unauthorized();
        }

        var user = await users.FindByIdAsync(stored.UserId.ToString());
        if (user is null)
        {
            return Error.Unauthorized();
        }

        var result = await IssueTokensAsync(user, cancellationToken, replacing: stored);
        return result;
    }

    public async Task RevokeAsync(string refreshToken, CancellationToken cancellationToken = default)
    {
        var hash = JwtTokenService.Hash(refreshToken);
        var stored = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, cancellationToken);
        if (stored is { RevokedAt: null })
        {
            stored.RevokedAt = clock.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    public async Task<Result<UserProfile>> GetProfileAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        return user is null ? Error.NotFound("User") : await ToProfileAsync(user);
    }

    public async Task<Result<UserProfile>> UpdateProfileAsync(Guid userId, UpdateProfileCommand command, CancellationToken cancellationToken = default)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return Error.NotFound("User");
        }

        user.DisplayName = command.DisplayName.Trim();
        user.City = string.IsNullOrWhiteSpace(command.City) ? null : command.City.Trim();
        user.IsReseller = command.IsReseller;
        user.Phone = PkFormats.NormalisePhone(command.Phone);
        user.Cnic = PkFormats.NormaliseCnic(command.Cnic);
        user.LicenceNo = string.IsNullOrWhiteSpace(command.LicenceNo) ? null : command.LicenceNo.Trim().ToUpperInvariant();
        var updated = await users.UpdateAsync(user);
        return updated.Succeeded ? await ToProfileAsync(user) : ToValidationError(updated);
    }

    private async Task<Result<AuthTokens>> IssueTokensAsync(AppUser user, CancellationToken cancellationToken, RefreshToken? replacing = null)
    {
        var now = clock.UtcNow;
        var profile = await ToProfileAsync(user);
        var (access, accessExpires) = tokens.CreateAccessToken(user, profile.Roles, now);
        var (refresh, refreshHash, refreshExpires) = tokens.CreateRefreshToken(now);

        if (replacing is not null)
        {
            replacing.RevokedAt = now;
            replacing.ReplacedByHash = refreshHash;
        }

        db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = refreshHash,
            CreatedAt = now,
            ExpiresAt = refreshExpires,
        });
        await db.SaveChangesAsync(cancellationToken);

        return new AuthTokens(access, accessExpires, refresh, refreshExpires, profile);
    }

    private async Task RevokeAllAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), cancellationToken);
    }

    private async Task<UserProfile> ToProfileAsync(AppUser user)
    {
        var roles = await users.GetRolesAsync(user);
        return new UserProfile(user.Id, user.Email ?? string.Empty, user.DisplayName, user.City, user.IsReseller, roles.ToList(), user.Phone, user.Cnic, user.LicenceNo);
    }

    private static Error ToValidationError(IdentityResult result)
    {
        var details = result.Errors
            .GroupBy(e => e.Code.Contains("Password", StringComparison.Ordinal) ? "Password" : "Email")
            .ToDictionary(g => g.Key, g => g.Select(e => e.Description).ToArray());
        return Error.Validation("The account could not be created.", details);
    }
}
