using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Piston.Api.Http;
using Piston.Application.Common;
using Piston.Application.Passports;
using Piston.Application.Rentals;
using Piston.Contracts.Passports;
using Piston.Domain.Users;

namespace Piston.Api.Controllers;

/// <summary>The owner's passport shares: create (link + QR returned once), list, revoke.</summary>
[ApiController]
[Authorize(Roles = Roles.Owner)]
public sealed class PassportsController : ControllerBase
{
    [HttpPost("api/vehicles/{vehicleId:guid}/passports")]
    [ProducesResponseType<CreatedPassportResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create(
        Guid vehicleId, CreatePassportRequest request, [FromServices] ICommandHandler<CreatePassportCommand, Result<CreatedPassportDto>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(request.ToCommand(vehicleId), ct)).ToActionResult(this, p => StatusCode(StatusCodes.Status201Created, p.ToResponse()));

    [HttpGet("api/vehicles/{vehicleId:guid}/passports")]
    [ProducesResponseType<IReadOnlyList<PassportShareResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListForVehicle(
        Guid vehicleId, [FromServices] IQueryHandler<ListPassportsQuery, Result<IReadOnlyList<PassportShareDto>>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new ListPassportsQuery(vehicleId), ct)).ToActionResult(this, l => Ok(l.Select(p => p.ToResponse()).ToList()));

    [HttpGet("api/passports")]
    [ProducesResponseType<IReadOnlyList<PassportShareResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromServices] IQueryHandler<ListPassportsQuery, Result<IReadOnlyList<PassportShareDto>>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new ListPassportsQuery(), ct)).ToActionResult(this, l => Ok(l.Select(p => p.ToResponse()).ToList()));

    /// <summary>Revokes the link at once; the public page then returns 404.</summary>
    [HttpDelete("api/passports/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Revoke(Guid id, [FromServices] ICommandHandler<RevokePassportCommand, Result> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new RevokePassportCommand(id), ct)).ToActionResult(this);
}

/// <summary>
/// What a buyer opens from the link or QR code. No sign-in. Unknown, expired and revoked tokens are all 404.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("api/public/passports")]
public sealed class PublicPassportsController : ControllerBase
{
    [HttpGet("{token}")]
    [ProducesResponseType<PublicPassportResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(string token, [FromServices] IQueryHandler<GetPublicPassportQuery, Result<PublicPassportDto>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new GetPublicPassportQuery(token), ct)).ToActionResult(this, p => Ok(p.ToResponse()));

    /// <summary>Printable PDF of the same passport, with its QR code.</summary>
    [HttpGet("{token}/pdf")]
    [Produces("application/pdf")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Pdf(string token, [FromServices] IQueryHandler<GetPublicPassportPdfQuery, Result<PdfFile>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new GetPublicPassportPdfQuery(token), ct)).ToActionResult(this, f => File(f.Content, "application/pdf", f.FileName));
}
