using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Piston.Api.Http;
using Piston.Application.Common;
using Piston.Application.Dashboard;
using Piston.Contracts.Dashboard;
using Piston.Domain.Users;

namespace Piston.Api.Controllers;

/// <summary>The owner's dashboard: cards and charts, and one table of every money record across all cars.</summary>
[ApiController]
[Authorize(Roles = Roles.Owner)]
public sealed class DashboardController : ControllerBase
{
    /// <summary>Cards (stock, spend, income, profit, maintenance) and the chart data.</summary>
    [HttpGet("api/dashboard/summary")]
    [ProducesResponseType<DashboardSummaryResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Summary(
        [FromServices] IQueryHandler<GetDashboardSummaryQuery, Result<DashboardSummaryDto>> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new GetDashboardSummaryQuery(), ct)).ToActionResult(this, s => Ok(s.ToResponse()));

    /// <summary>Fuel, service and expense records of every car: filter (dates, car, kind, category, evidence, text), sort and page.</summary>
    [HttpGet("api/dashboard/records")]
    [ProducesResponseType<DashboardRecordsResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Records(
        [FromQuery] DashboardRecordsFilter filter,
        [FromServices] IQueryHandler<GetDashboardRecordsQuery, Result<DashboardRecordsDto>> handler,
        CancellationToken ct) =>
        (await handler.HandleAsync(filter.ToQuery(), ct)).ToActionResult(this, r => Ok(r.ToResponse()));
}
