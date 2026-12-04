using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Piston.Api.Http;
using Piston.Application.Admin;
using Piston.Application.Common;
using Piston.Contracts.Admin;
using Piston.Domain.Users;

namespace Piston.Api.Controllers;

/// <summary>
/// Admin only: the user list (read-only) and the reference data behind every owner's forms. There is no endpoint
/// here that reads or changes an owner's vehicles or records.
/// </summary>
[ApiController]
[Authorize(Roles = Roles.Admin)]
[Route("api/admin")]
public sealed class AdminController : ControllerBase
{
    [HttpGet("users")]
    [ProducesResponseType<IReadOnlyList<UserSummaryResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Users([FromServices] IQueryHandler<ListUsersQuery, Result<IReadOnlyList<UserSummary>>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new ListUsersQuery(), ct)).ToActionResult(this, l => Ok(l.Select(u => u.ToResponse()).ToList()));

    // ---- Makes and models (GET for everyone is api/reference/makes) ----

    [HttpPost("makes")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> AddMake(SaveMakeRequest request, [FromServices] ICommandHandler<SaveMakeCommand, Result<Guid>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new SaveMakeCommand(null, request.Name ?? string.Empty, request.Models ?? []), ct))
        .ToActionResult(this, id => StatusCode(StatusCodes.Status201Created, new { id }));

    [HttpPut("makes/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateMake(Guid id, SaveMakeRequest request, [FromServices] ICommandHandler<SaveMakeCommand, Result<Guid>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new SaveMakeCommand(id, request.Name ?? string.Empty, request.Models ?? []), ct))
        .ToActionResult(this, _ => NoContent());

    /// <summary>Cars keep their make and model as text, so deleting a make changes no car.</summary>
    [HttpDelete("makes/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteMake(Guid id, [FromServices] ICommandHandler<DeleteMakeCommand, Result> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new DeleteMakeCommand(id), ct)).ToActionResult(this);

    // ---- Suggested service intervals (copied to new cars, owner confirms) ----

    [HttpGet("service-intervals")]
    [ProducesResponseType<IReadOnlyList<ServiceIntervalResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Intervals([FromServices] IQueryHandler<ListIntervalsQuery, Result<IReadOnlyList<IntervalDto>>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new ListIntervalsQuery(), ct)).ToActionResult(this, l => Ok(l.Select(i => i.ToResponse()).ToList()));

    [HttpPost("service-intervals")]
    [ProducesResponseType<ServiceIntervalResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> AddInterval(SaveServiceIntervalRequest request, [FromServices] ICommandHandler<SaveIntervalCommand, Result<IntervalDto>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(request.ToCommand(null), ct)).ToActionResult(this, i => StatusCode(StatusCodes.Status201Created, i.ToResponse()));

    [HttpPut("service-intervals/{id:guid}")]
    [ProducesResponseType<ServiceIntervalResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateInterval(Guid id, SaveServiceIntervalRequest request, [FromServices] ICommandHandler<SaveIntervalCommand, Result<IntervalDto>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(request.ToCommand(id), ct)).ToActionResult(this, i => Ok(i.ToResponse()));

    [HttpDelete("service-intervals/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteInterval(Guid id, [FromServices] ICommandHandler<DeleteIntervalCommand, Result> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new DeleteIntervalCommand(id), ct)).ToActionResult(this);
}
