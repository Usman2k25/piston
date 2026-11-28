using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Piston.Api.Http;
using Piston.Application.Common;
using Piston.Application.Sync;
using Piston.Contracts.Sync;
using Piston.Domain.Users;

namespace Piston.Api.Controllers;

/// <summary>Offline sync for the mobile app: push queued operations (each applied once), pull a cache snapshot.</summary>
[ApiController]
[Authorize(Roles = Roles.Owner)]
public sealed class SyncController : ControllerBase
{
    /// <summary>
    /// Applies the operations in order. Each result says Applied, Duplicate (applied by an earlier push, same
    /// ResultId), Conflict (server data changed, e.g. the car was sold) or Rejected (invalid). 200 for any valid batch.
    /// </summary>
    [HttpPost("api/sync/push")]
    [ProducesResponseType<SyncPushResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Push(
        SyncPushRequest request, [FromServices] ICommandHandler<PushSyncCommand, Result<SyncPushResultDto>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(request.ToCommand(), ct)).ToActionResult(this, r => Ok(r.ToResponse()));

    /// <summary>Cars changed since <paramref name="since"/> (all if omitted), all car ids, and the dashboard summary.</summary>
    [HttpGet("api/sync/pull")]
    [ProducesResponseType<SyncPullResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Pull(
        [FromQuery] DateTimeOffset? since, [FromServices] IQueryHandler<PullSyncQuery, Result<SyncPullDto>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new PullSyncQuery(since), ct)).ToActionResult(this, p => Ok(p.ToResponse()));
}
