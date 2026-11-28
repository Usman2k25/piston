using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Piston.Api.Http;
using Piston.Application.Common;
using Piston.Application.Jobs;
using Piston.Contracts.Jobs;
using Piston.Domain.Users;

namespace Piston.Api.Controllers;

/// <summary>Background jobs of the signed-in owner. Live progress also arrives over SignalR (Job* events).</summary>
[ApiController]
[Authorize(Roles = Roles.Owner)]
public sealed class JobsController : ControllerBase
{
    [HttpGet("api/jobs")]
    [ProducesResponseType<IReadOnlyList<JobResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(
        [FromServices] IQueryHandler<ListJobsQuery, Result<IReadOnlyList<JobDto>>> handler, CancellationToken ct, [FromQuery] int take = 20) =>
        (await handler.HandleAsync(new ListJobsQuery(take), ct)).ToActionResult(this, l => Ok(l.Select(j => j.ToResponse()).ToList()));

    /// <summary>One job. Someone else's job is 404.</summary>
    [HttpGet("api/jobs/{jobId:guid}")]
    [ProducesResponseType<JobResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid jobId, [FromServices] IQueryHandler<GetJobQuery, Result<JobDto>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new GetJobQuery(jobId), ct)).ToActionResult(this, j => Ok(j.ToResponse()));

    /// <summary>Queues the invoice-reader stub (Phase 5 demo of the queue, retries and live status). 202 + the job.</summary>
    [HttpPost("api/jobs/demo")]
    [ProducesResponseType<JobResponse>(StatusCodes.Status202Accepted)]
    public async Task<IActionResult> Demo(
        DemoJobRequest request, [FromServices] ICommandHandler<QueueDemoJobCommand, Result<JobDto>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new QueueDemoJobCommand(request.FailFirstAttempts, request.Seconds), ct))
        .ToActionResult(this, j => Accepted($"/api/jobs/{j.Id}", j.ToResponse()));
}
