using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Piston.Api.Http;

/// <summary>
/// ASP.NET Core rate limiter for the endpoints that can call the AI model, so one user (or one anonymous
/// visitor) cannot use up Groq's free tier. Signed-in owners are counted per user id, buyers per IP address.
/// Over the limit = 429 with a ProblemDetails body the client shows as is.
/// </summary>
public static class RateLimits
{
    public const string Ai = "ai";
    public const string AiPublic = "ai-public";

    public static IServiceCollection AddPistonRateLimits(this IServiceCollection services, IConfiguration configuration)
    {
        var perUser = configuration.GetValue("RateLimits:AiPerUserPerMinute", 20);
        var perIp = configuration.GetValue("RateLimits:AiPublicPerIpPerMinute", 10);

        return services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(Ai, http => ReachesModel(http.Request)
                ? RateLimitPartition.GetFixedWindowLimiter(
                    http.User.FindFirstValue("sub") ?? http.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? http.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
                    _ => Window(perUser))
                : RateLimitPartition.GetNoLimiter("facts-only"));
            options.AddPolicy(AiPublic, http => RateLimitPartition.GetFixedWindowLimiter(
                http.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
                _ => Window(perIp)));
            options.OnRejected = async (context, ct) =>
            {
                var problem = new ProblemDetails
                {
                    Status = StatusCodes.Status429TooManyRequests,
                    Title = "Too many AI requests. Wait a minute and try again.",
                };
                problem.Extensions["code"] = "rate_limited";
                context.HttpContext.Response.Headers.RetryAfter = "60";
                await context.HttpContext.Response.WriteAsJsonAsync(problem, ct);
            };
        });
    }

    /// <summary>
    /// GETs of insights, the plan and resale readiness only reach the model with ?explain=true or ?draft=true;
    /// without them they are plain C# facts and are not counted. Every POST (chat, invoice upload) is counted.
    /// </summary>
    private static bool ReachesModel(HttpRequest request) =>
        !HttpMethods.IsGet(request.Method)
        || IsTrue(request.Query["explain"]) || IsTrue(request.Query["draft"]);

    private static bool IsTrue(Microsoft.Extensions.Primitives.StringValues value) =>
        bool.TryParse(value.ToString(), out var b) && b;

    private static FixedWindowRateLimiterOptions Window(int permits) => new()
    {
        PermitLimit = Math.Max(1, permits),
        Window = TimeSpan.FromMinutes(1),
        QueueLimit = 0,
    };
}
