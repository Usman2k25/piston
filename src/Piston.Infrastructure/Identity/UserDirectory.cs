using Microsoft.EntityFrameworkCore;
using Piston.Application.Admin;
using Piston.Application.Common;
using Piston.Infrastructure.Persistence;

namespace Piston.Infrastructure.Identity;

/// <summary>
/// The admin's read-only user list, straight from Identity's tables: profile, roles, lock-out state and how many
/// cars each user has (a count only; the admin never sees an owner's records).
/// </summary>
public sealed class UserDirectory(PistonDbContext db, IClock clock) : IUserDirectory
{
    public async Task<IReadOnlyList<UserSummary>> ListAsync(CancellationToken cancellationToken = default)
    {
        var users = await db.Users.AsNoTracking().OrderBy(u => u.CreatedAt).ToListAsync(cancellationToken);

        var roles = await (
            from userRole in db.UserRoles
            join role in db.Roles on userRole.RoleId equals role.Id
            select new { userRole.UserId, role.Name })
            .ToListAsync(cancellationToken);
        var rolesByUser = roles.ToLookup(r => r.UserId, r => r.Name ?? string.Empty);

        var vehicleCounts = await db.Vehicles.AsNoTracking()
            .GroupBy(v => v.OwnerId)
            .Select(g => new { OwnerId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.OwnerId, x => x.Count, cancellationToken);

        var now = clock.UtcNow;
        return users.Select(u => new UserSummary(
                u.Id,
                u.Email ?? string.Empty,
                u.DisplayName,
                u.City,
                u.IsReseller,
                rolesByUser[u.Id].OrderBy(r => r).ToList(),
                u.CreatedAt,
                vehicleCounts.GetValueOrDefault(u.Id),
                u.LockoutEnd is { } end && end > now))
            .ToList();
    }
}
