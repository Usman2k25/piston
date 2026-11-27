using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Piston.Application.Common;
using Piston.Domain.Audit;
using Piston.Infrastructure.Persistence;

namespace Piston.Infrastructure.Services;

/// <summary>Real time from the .NET TimeProvider. "Today" is Pakistan's date (UTC+5, no daylight saving).</summary>
public sealed class SystemClock(TimeProvider time) : IClock
{
    private static readonly TimeSpan PakistanOffset = TimeSpan.FromHours(5);

    public DateTimeOffset UtcNow => time.GetUtcNow();

    public DateOnly Today => DateOnly.FromDateTime(UtcNow.ToOffset(PakistanOffset).DateTime);
}

/// <summary>Reads the caller from the validated JWT on the current HTTP request.</summary>
public sealed class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public const string UserIdClaim = "sub";

    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true;

    public Guid UserId =>
        Guid.TryParse(Principal?.FindFirstValue(UserIdClaim), out var id)
            ? id
            : throw new InvalidOperationException("No signed-in user on this request.");

    public bool IsInRole(string role) => Principal?.IsInRole(role) == true;
}

/// <summary>Adds an audit row to the same DbContext, so it is saved in the same transaction as the change.</summary>
public sealed class AuditLog(PistonDbContext db, ICurrentUser currentUser, IClock clock) : IAuditLog
{
    public void Record(string entityType, Guid entityId, string action, Guid? vehicleId = null)
    {
        Guid? userId = currentUser.IsAuthenticated ? currentUser.UserId : null;
        db.AuditEvents.Add(new AuditEvent(userId, vehicleId, entityType, entityId, action, clock.UtcNow));
    }
}
