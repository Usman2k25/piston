using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Piston.Api.Middleware;

/// <summary>
/// Last line of defence: turns any unhandled exception into a 500 ProblemDetails response.
/// Expected failures never reach here; they travel as Result errors (see ResultExtensions).
/// </summary>
public sealed class GlobalExceptionHandler(
    IProblemDetailsService problemDetails,
    IHostEnvironment environment,
    ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        logger.LogError(exception, "Unhandled exception for {Method} {Path}", httpContext.Request.Method, httpContext.Request.Path);

        httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;
        var problem = new ProblemDetails
        {
            Status = StatusCodes.Status500InternalServerError,
            Title = "Something went wrong on the server.",
            Type = "https://tools.ietf.org/html/rfc9110#section-15.6.1",

            // Exception details only in Development; never leak internals in production.
            Detail = environment.IsDevelopment() ? exception.Message : null,
        };
        problem.Extensions["traceId"] = httpContext.TraceIdentifier;

        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
            Exception = exception,
        });
    }
}
