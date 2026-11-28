using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Piston.Api.Http;
using Piston.Application.Ai;
using Piston.Application.Common;
using Piston.Contracts.Ai;
using Piston.Domain.Users;

namespace Piston.Api.Controllers;

/// <summary>
/// The owner's AI assistant: vehicle chat (RAG with sources), insights, maintenance planner, resale readiness and
/// the invoice reader. Calls that reach the model are rate-limited per user ("ai" policy) to protect the free tier.
/// Every answer works without the AI too (facts, sources, empty drafts).
/// </summary>
[ApiController]
[Authorize(Roles = Roles.Owner)]
public sealed class AiController : ControllerBase
{
    /// <summary>Whether the model and the embedding model are available (the page shows it).</summary>
    [HttpGet("api/ai/status")]
    [ProducesResponseType<AiStatusResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Status([FromServices] IQueryHandler<GetAiStatusQuery, Result<AiStatusDto>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new GetAiStatusQuery(), ct)).ToActionResult(this, s => Ok(s.ToResponse()));

    /// <summary>Ask about one car (or all). The answer cites the records and guides it used.</summary>
    [HttpPost("api/ai/chat")]
    [EnableRateLimiting(RateLimits.Ai)]
    [ProducesResponseType<AiAnswerResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Chat(AskAiRequest request, [FromServices] ICommandHandler<AskAiCommand, Result<AiAnswerDto>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new AskAiCommand(request.ConversationId, request.VehicleId, request.Question ?? string.Empty), ct))
        .ToActionResult(this, a => Ok(a.ToResponse()));

    [HttpGet("api/ai/conversations")]
    [ProducesResponseType<IReadOnlyList<AiConversationSummaryResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Conversations(
        [FromServices] IQueryHandler<ListAiConversationsQuery, Result<IReadOnlyList<AiConversationSummaryDto>>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new ListAiConversationsQuery(), ct)).ToActionResult(this, l => Ok(l.Select(c => c.ToResponse()).ToList()));

    [HttpGet("api/ai/conversations/{id:guid}")]
    [ProducesResponseType<AiConversationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Conversation(Guid id, [FromServices] IQueryHandler<GetAiConversationQuery, Result<AiConversationDto>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new GetAiConversationQuery(id), ct)).ToActionResult(this, c => Ok(c.ToResponse()));

    /// <summary>Queues indexing of every record the owner has (e.g. history entered before the AI existed).</summary>
    [HttpPost("api/ai/reindex")]
    [ProducesResponseType<ReindexResponse>(StatusCodes.Status202Accepted)]
    public async Task<IActionResult> Reindex([FromServices] ICommandHandler<ReindexRecordsCommand, Result<int>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new ReindexRecordsCommand(), ct)).ToActionResult(this, n => Accepted(new ReindexResponse(n)));

    // ---- One car ----

    /// <summary>Facts found by the insight rules; <paramref name="explain"/>=true adds the AI's explanation.</summary>
    [HttpGet("api/vehicles/{vehicleId:guid}/insights")]
    [EnableRateLimiting(RateLimits.Ai)]
    [ProducesResponseType<VehicleInsightsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Insights(
        Guid vehicleId, [FromServices] IQueryHandler<GetVehicleInsightsQuery, Result<VehicleInsightsDto>> handler, CancellationToken ct, [FromQuery] bool explain = false) =>
        (await handler.HandleAsync(new GetVehicleInsightsQuery(vehicleId, explain), ct)).ToActionResult(this, i => Ok(i.ToResponse()));

    /// <summary>Due / overdue list from the owner-confirmed intervals (C#); <paramref name="explain"/>=true adds the AI's summary.</summary>
    [HttpGet("api/vehicles/{vehicleId:guid}/maintenance-plan")]
    [EnableRateLimiting(RateLimits.Ai)]
    [ProducesResponseType<MaintenancePlanResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> MaintenancePlan(
        Guid vehicleId, [FromServices] IQueryHandler<GetMaintenancePlanQuery, Result<MaintenancePlanDto>> handler, CancellationToken ct, [FromQuery] bool explain = false) =>
        (await handler.HandleAsync(new GetMaintenancePlanQuery(vehicleId, explain), ct)).ToActionResult(this, p => Ok(p.ToResponse()));

    /// <summary>Adds the suggested intervals (unconfirmed) the car does not have yet.</summary>
    [HttpPost("api/vehicles/{vehicleId:guid}/maintenance-schedules/suggest")]
    [ProducesResponseType<MaintenancePlanResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Suggest(
        Guid vehicleId, [FromServices] ICommandHandler<SuggestSchedulesCommand, Result<MaintenancePlanDto>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new SuggestSchedulesCommand(vehicleId), ct)).ToActionResult(this, p => Ok(p.ToResponse()));

    /// <summary>An interval typed in by the owner (confirmed at once).</summary>
    [HttpPost("api/vehicles/{vehicleId:guid}/maintenance-schedules")]
    [ProducesResponseType<MaintenancePlanResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> AddSchedule(
        Guid vehicleId, AddScheduleRequest request, [FromServices] ICommandHandler<AddScheduleCommand, Result<MaintenancePlanDto>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(request.ToCommand(vehicleId), ct)).ToActionResult(this, p => Ok(p.ToResponse()));

    /// <summary>The owner accepts (and may edit) an interval; only then does it raise reminders.</summary>
    [HttpPut("api/maintenance-schedules/{id:guid}/confirm")]
    [ProducesResponseType<MaintenancePlanResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ConfirmSchedule(
        Guid id, ConfirmScheduleRequest request, [FromServices] ICommandHandler<ConfirmScheduleCommand, Result<MaintenancePlanDto>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new ConfirmScheduleCommand(id, request.IntervalKm, request.IntervalMonths), ct)).ToActionResult(this, p => Ok(p.ToResponse()));

    [HttpDelete("api/maintenance-schedules/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteSchedule(Guid id, [FromServices] ICommandHandler<DeleteScheduleCommand, Result> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new DeleteScheduleCommand(id), ct)).ToActionResult(this);

    /// <summary>What a buyer will look for (C# checks); <paramref name="draft"/>=true adds an AI-written listing text.</summary>
    [HttpGet("api/vehicles/{vehicleId:guid}/resale-readiness")]
    [EnableRateLimiting(RateLimits.Ai)]
    [ProducesResponseType<ResaleReadinessResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ResaleReadiness(
        Guid vehicleId, [FromServices] IQueryHandler<GetResaleReadinessQuery, Result<ResaleReadinessDto>> handler, CancellationToken ct, [FromQuery] bool draft = false) =>
        (await handler.HandleAsync(new GetResaleReadinessQuery(vehicleId, draft), ct)).ToActionResult(this, r => Ok(r.ToResponse()));

    // ---- Invoice reader ----

    /// <summary>Upload an invoice (PDF or photo ≤ 10 MB). 202 + the job; progress arrives over SignalR.</summary>
    [HttpPost("api/ai/invoices")]
    [EnableRateLimiting(RateLimits.Ai)]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(UploadLimits.RequestBytes)]
    [ProducesResponseType<QueuedInvoiceResponse>(StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> QueueInvoice(
        [FromForm] InvoiceUploadForm form, [FromServices] ICommandHandler<QueueInvoiceCommand, Result<QueuedInvoiceDto>> handler, CancellationToken ct)
    {
        await using var stream = form.File.OpenReadStream();
        var result = await handler.HandleAsync(
            new QueueInvoiceCommand(form.VehicleId, form.File.FileName, form.File.ContentType, form.File.Length, stream), ct);
        return result.ToActionResult(this, q => Accepted($"/api/ai/invoices/{q.Job.Id}", q.ToResponse()));
    }

    /// <summary>The job and, once completed, the draft to review.</summary>
    [HttpGet("api/ai/invoices/{jobId:guid}")]
    [ProducesResponseType<InvoiceStatusResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Invoice(Guid jobId, [FromServices] IQueryHandler<GetInvoiceDraftQuery, Result<InvoiceDraftStatusDto>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new GetInvoiceDraftQuery(jobId), ct)).ToActionResult(this, s => Ok(s.ToResponse()));

    /// <summary>The owner confirms the (edited) draft: a service record (+ expenses) is created and the invoice attached.</summary>
    [HttpPost("api/ai/invoices/{jobId:guid}/confirm")]
    [ProducesResponseType<ConfirmedInvoiceResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ConfirmInvoice(
        Guid jobId, ConfirmInvoiceRequest request, [FromServices] ICommandHandler<ConfirmInvoiceCommand, Result<ConfirmedInvoiceDto>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(request.ToCommand(jobId), ct)).ToActionResult(this, c => StatusCode(StatusCodes.Status201Created, c.ToResponse()));
}

public sealed class InvoiceUploadForm
{
    public required IFormFile File { get; init; }

    public Guid VehicleId { get; init; }
}

/// <summary>A buyer's question about a shared passport. No sign-in; rate-limited per IP address.</summary>
[ApiController]
[AllowAnonymous]
public sealed class PublicPassportAiController : ControllerBase
{
    [HttpPost("api/public/passports/{token}/ask")]
    [EnableRateLimiting(RateLimits.AiPublic)]
    [ProducesResponseType<PassportAnswerResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Ask(
        string token, AskPassportRequest request, [FromServices] ICommandHandler<AskPassportCommand, Result<PassportAnswerDto>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new AskPassportCommand(token, request.Question ?? string.Empty), ct)).ToActionResult(this, a => Ok(a.ToResponse()));
}

/// <summary>Global knowledge (guides) the AI may quote for every owner and buyer. Admin only.</summary>
[ApiController]
[Authorize(Roles = Roles.Admin)]
[Route("api/admin/knowledge")]
public sealed class AdminKnowledgeController : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<KnowledgeDocumentResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromServices] IQueryHandler<ListKnowledgeQuery, Result<IReadOnlyList<KnowledgeDocumentDto>>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new ListKnowledgeQuery(), ct)).ToActionResult(this, l => Ok(l.Select(d => d.ToResponse()).ToList()));

    /// <summary>Upload a guide (.pdf, .md, .txt ≤ 5 MB). 202: chunking and embedding run as a background job.</summary>
    [HttpPost]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(UploadLimits.RequestBytes)]
    [ProducesResponseType<QueuedKnowledgeResponse>(StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Upload(
        [FromForm] KnowledgeUploadForm form, [FromServices] ICommandHandler<UploadKnowledgeCommand, Result<QueuedKnowledgeDto>> handler, CancellationToken ct)
    {
        if (form.File.Length > KnowledgeFileTypes.MaxBytes)
        {
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "Files must be smaller than 5 MB.");
        }

        using var buffer = new MemoryStream();
        await form.File.CopyToAsync(buffer, ct);
        var result = await handler.HandleAsync(
            new UploadKnowledgeCommand(form.Title ?? Path.GetFileNameWithoutExtension(form.File.FileName), form.Make, form.Model,
                form.File.FileName, form.File.ContentType, buffer.ToArray()), ct);
        return result.ToActionResult(this, q => Accepted(q.ToResponse()));
    }

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, [FromServices] ICommandHandler<DeleteKnowledgeCommand, Result> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new DeleteKnowledgeCommand(id), ct)).ToActionResult(this);
}

public sealed class KnowledgeUploadForm
{
    public required IFormFile File { get; init; }

    public string? Title { get; init; }

    public string? Make { get; init; }

    public string? Model { get; init; }
}
