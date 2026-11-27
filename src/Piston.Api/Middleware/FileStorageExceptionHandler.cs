using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Piston.Application.Common;

namespace Piston.Api.Middleware;

/// <summary>Storage down or misconfigured → 503 with a readable message (the rest of the app keeps working).</summary>
public sealed class FileStorageExceptionHandler(IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not FileStorageUnavailableException storage)
        {
            return false;
        }

        httpContext.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        var problem = new ProblemDetails { Status = StatusCodes.Status503ServiceUnavailable, Title = storage.Message };
        problem.Extensions["code"] = "storage_unavailable";

        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
            Exception = exception,
        });
    }
}
