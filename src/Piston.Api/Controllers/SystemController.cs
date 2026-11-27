using Microsoft.AspNetCore.Mvc;
using Piston.Contracts.System;

namespace Piston.Api.Controllers;

/// <summary>Basic information about the running API. Used by the clients' "API online" indicator.</summary>
[ApiController]
[Route("api/system")]
public sealed class SystemController(IHostEnvironment environment, TimeProvider timeProvider) : ControllerBase
{
    /// <summary>Name, version and environment of the API.</summary>
    [HttpGet("info")]
    [ProducesResponseType<ApiInfoResponse>(StatusCodes.Status200OK)]
    public ActionResult<ApiInfoResponse> GetInfo()
    {
        var version = typeof(SystemController).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";
        return Ok(new ApiInfoResponse("Piston API", version, environment.EnvironmentName, timeProvider.GetUtcNow()));
    }
}
