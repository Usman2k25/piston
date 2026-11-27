using Microsoft.AspNetCore.Mvc;
using Piston.Application.Common;

namespace Piston.Api.Http;

/// <summary>
/// The one place where Application Result errors become HTTP status codes.
/// Controllers call ToActionResult and never pick status codes for failures themselves.
/// </summary>
public static class ResultExtensions
{
    public static IActionResult ToActionResult(this Result result, ControllerBase controller) =>
        result.IsSuccess ? controller.NoContent() : ToProblem(result.Error!);

    public static IActionResult ToActionResult<T>(this Result<T> result, ControllerBase controller, Func<T, IActionResult>? onSuccess = null)
    {
        if (result.IsFailure)
        {
            return ToProblem(result.Error!);
        }

        return onSuccess is null ? controller.Ok(result.Value) : onSuccess(result.Value);
    }

    public static int ToStatusCode(this ErrorType type) => type switch
    {
        ErrorType.Validation => StatusCodes.Status400BadRequest,
        ErrorType.Forbidden => StatusCodes.Status403Forbidden,
        ErrorType.NotFound => StatusCodes.Status404NotFound,
        ErrorType.Conflict => StatusCodes.Status409Conflict,
        ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
        _ => StatusCodes.Status500InternalServerError,
    };

    private static ObjectResult ToProblem(Error error)
    {
        var status = error.Type.ToStatusCode();

        ProblemDetails problem = error is { Type: ErrorType.Validation, Details: not null }
            ? new ValidationProblemDetails(error.Details.ToDictionary(kv => kv.Key, kv => kv.Value))
            : new ProblemDetails();

        problem.Status = status;
        problem.Title = error.Message;
        problem.Extensions["code"] = error.Code;

        return new ObjectResult(problem) { StatusCode = status };
    }
}
