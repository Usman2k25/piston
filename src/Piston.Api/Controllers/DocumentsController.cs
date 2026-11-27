using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Piston.Api.Http;
using Piston.Application.Common;
using Piston.Application.Documents;
using Piston.Contracts.Documents;
using Piston.Domain.Users;
using DD = Piston.Domain.Documents;

namespace Piston.Api.Controllers;

/// <summary>Receipts, invoices and photos in the private Supabase bucket. Lists are under api/vehicles/{id}/documents.</summary>
[ApiController]
[Route("api/documents")]
[Authorize(Roles = Roles.Owner)]
public sealed class DocumentsController : ControllerBase
{
    /// <summary>Upload a PDF or photo (≤ 10 MB) for a car, optionally attached to one of its records.</summary>
    [HttpPost]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(UploadLimits.RequestBytes)]
    [ProducesResponseType<DocumentResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Upload(
        [FromForm] UploadDocumentForm form,
        [FromServices] ICommandHandler<UploadDocumentCommand, Result<DocumentDto>> handler,
        CancellationToken cancellationToken)
    {
        await using var stream = form.File.OpenReadStream();
        var command = new UploadDocumentCommand(
            form.VehicleId,
            form.File.FileName,
            form.File.ContentType,
            form.File.Length,
            stream,
            ContractMapping.MapEnum<DocumentType, DD.DocumentType>(form.DocumentType),
            form.LinkedRecordType is { } t ? ContractMapping.MapEnum<LinkedRecordType, DD.LinkedRecordType>(t) : null,
            form.LinkedRecordId);

        var result = await handler.HandleAsync(command, cancellationToken);
        return result.ToActionResult(this, d => StatusCode(StatusCodes.Status201Created, d.ToResponse()));
    }

    /// <summary>A signed link valid for 5 minutes. Only the owner can get one.</summary>
    [HttpGet("{id:guid}/download")]
    [ProducesResponseType<DocumentDownloadResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Download(
        Guid id,
        [FromServices] IQueryHandler<GetDocumentDownloadQuery, Result<DocumentDownloadDto>> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new GetDocumentDownloadQuery(id), cancellationToken);
        return result.ToActionResult(this, d => Ok(new DocumentDownloadResponse(d.Url, d.ExpiresAt)));
    }

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(
        Guid id,
        [FromServices] ICommandHandler<DeleteDocumentCommand, Result> handler,
        CancellationToken cancellationToken) =>
        (await handler.HandleAsync(new DeleteDocumentCommand(id), cancellationToken)).ToActionResult(this);
}

/// <summary>The multipart form of an upload (an HTTP detail, so it lives in the API, not in Contracts).</summary>
public sealed class UploadDocumentForm
{
    public required IFormFile File { get; init; }

    public Guid VehicleId { get; init; }

    public DocumentType DocumentType { get; init; } = DocumentType.Receipt;

    public LinkedRecordType? LinkedRecordType { get; init; }

    public Guid? LinkedRecordId { get; init; }
}
