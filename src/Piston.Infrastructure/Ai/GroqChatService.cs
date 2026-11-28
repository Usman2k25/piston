using System.ClientModel;
using System.ComponentModel;
using System.Net;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using Microsoft.SemanticKernel.Connectors.OpenAI;
using OpenAI;
using Piston.Application.Ai;
using Piston.Infrastructure.Options;

namespace Piston.Infrastructure.Ai;

/// <summary>
/// <see cref="IAiChatService"/> on Microsoft Semantic Kernel. Groq speaks the OpenAI API, so SK's OpenAI
/// connector is pointed at https://api.groq.com/openai/v1 with the Groq key. Models come from config
/// (Groq:ChatModel, Groq:VisionModel, Groq:FallbackModel). When the main model is rate-limited or gone, the
/// fallback model is tried once; if that fails too, callers get an <see cref="AiUnavailableException"/>.
/// </summary>
public sealed class GroqChatService : IAiChatService
{
    private readonly GroqOptions _groq;
    private readonly AiOptions _ai;
    private readonly ILogger<GroqChatService> _logger;
    private readonly Lazy<OpenAIClient> _client;

    public GroqChatService(IOptions<GroqOptions> groq, IOptions<AiOptions> ai, ILogger<GroqChatService> logger)
    {
        _groq = groq.Value;
        _ai = ai.Value;
        _logger = logger;
        _client = new Lazy<OpenAIClient>(() => new OpenAIClient(
            new ApiKeyCredential(_groq.ApiKey),
            new OpenAIClientOptions { Endpoint = new Uri(_groq.Endpoint), NetworkTimeout = TimeSpan.FromSeconds(_ai.TimeoutSeconds) }));
    }

    public bool IsEnabled => _ai.Enabled && _groq.IsConfigured && !string.IsNullOrWhiteSpace(_groq.ChatModel);

    public async Task<string> CompleteAsync(AiChatRequest request, CancellationToken cancellationToken = default)
    {
        if (!IsEnabled)
        {
            throw new AiUnavailableException("The AI is switched off (no Groq key configured).");
        }

        var primary = request.Model == AiModelKind.Vision ? _groq.VisionModel : _groq.ChatModel;
        if (string.IsNullOrWhiteSpace(primary))
        {
            throw new AiUnavailableException("No AI model is configured for this task.");
        }

        try
        {
            return await RunAsync(primary, request, cancellationToken);
        }
        catch (Exception ex) when (ShouldTryFallback(ex) && request.Model == AiModelKind.Chat
                                   && !string.IsNullOrWhiteSpace(_groq.FallbackModel) && _groq.FallbackModel != primary)
        {
            _logger.LogWarning(ex, "Model {Model} failed; trying fallback {Fallback}", primary, _groq.FallbackModel);
            try
            {
                return await RunAsync(_groq.FallbackModel, request, cancellationToken);
            }
            catch (Exception inner) when (IsModelFailure(inner, cancellationToken))
            {
                throw Friendly(inner);
            }
        }
        catch (Exception ex) when (IsModelFailure(ex, cancellationToken))
        {
            throw Friendly(ex);
        }
    }

    private async Task<string> RunAsync(string model, AiChatRequest request, CancellationToken cancellationToken)
    {
        // A small kernel per call: the shared HTTP client is reused, the plugin is bound to this request's car.
        var builder = Kernel.CreateBuilder();
        builder.AddOpenAIChatCompletion(model, _client.Value);
        var kernel = builder.Build();
        if (request.Tools is { } tools)
        {
            kernel.Plugins.AddFromObject(new VehicleDataPlugin(tools), "VehicleData");
        }

        var history = new ChatHistory(request.SystemPrompt);
        for (var i = 0; i < request.Messages.Count; i++)
        {
            var turn = request.Messages[i];
            var isLast = i == request.Messages.Count - 1;
            if (turn.Role == AiChatRole.Assistant)
            {
                history.AddAssistantMessage(turn.Content);
            }
            else if (isLast && request.Image is { } image)
            {
                history.AddUserMessage([new TextContent(turn.Content), new ImageContent(image.Bytes, image.ContentType)]);
            }
            else
            {
                history.AddUserMessage(turn.Content);
            }
        }

        var settings = new OpenAIPromptExecutionSettings
        {
            MaxTokens = request.MaxTokens,
            Temperature = 0.2,
            FunctionChoiceBehavior = request.Tools is null ? null : FunctionChoiceBehavior.Auto(),
            ResponseFormat = request.JsonOutput ? "json_object" : null,
        };

        var chat = kernel.GetRequiredService<IChatCompletionService>();
        var reply = await chat.GetChatMessageContentAsync(history, settings, kernel, cancellationToken);
        return reply.Content ?? string.Empty;
    }

    private static HttpStatusCode? StatusOf(Exception ex) => ex switch
    {
        HttpOperationException h => h.StatusCode,
        ClientResultException c when c.Status > 0 => (HttpStatusCode)c.Status,
        HttpRequestException r => r.StatusCode,
        _ => ex.InnerException is null ? null : StatusOf(ex.InnerException),
    };

    /// <summary>Rate limit, removed/unknown model or a server error: another model may still answer.</summary>
    private static bool ShouldTryFallback(Exception ex) =>
        StatusOf(ex) is HttpStatusCode.TooManyRequests or HttpStatusCode.NotFound or HttpStatusCode.BadRequest or >= HttpStatusCode.InternalServerError;

    /// <summary>Anything that went wrong with the model call itself (not our own bug, not a cancelled request).</summary>
    private static bool IsModelFailure(Exception ex, CancellationToken ct) =>
        !ct.IsCancellationRequested && ex is HttpOperationException or ClientResultException or HttpRequestException or TaskCanceledException or KernelException;

    private AiUnavailableException Friendly(Exception ex)
    {
        _logger.LogWarning(ex, "AI call failed");
        var message = StatusOf(ex) switch
        {
            HttpStatusCode.TooManyRequests => "The AI is busy (free-tier rate limit). Try again in a minute.",
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "The AI key was refused. Check Groq:ApiKey.",
            HttpStatusCode.NotFound => "The configured AI model is not available. Check Groq:ChatModel.",
            _ when ex is TaskCanceledException => "The AI took too long to answer. Try again.",
            _ => "The AI could not answer right now. Try again later.",
        };
        return new AiUnavailableException(message, ex);
    }
}

/// <summary>
/// The Semantic Kernel plugin the chat model can call for exact numbers. Each function only forwards to
/// <see cref="VehicleDataTools"/> (Application), which is bound to one owner's car.
/// </summary>
public sealed class VehicleDataPlugin(VehicleDataTools tools)
{
    [KernelFunction("get_cost_summary")]
    [Description("Total recorded running costs of this car (fuel, services, other), distance, cost per km and fuel economy, calculated by Piston.")]
    public Task<string> GetCostSummaryAsync(CancellationToken cancellationToken) => tools.GetCostSummaryAsync(cancellationToken);

    [KernelFunction("get_last_service")]
    [Description("The most recent service of this car of one kind, with date, odometer, workshop, parts and cost, and km driven since.")]
    public Task<string> GetLastServiceAsync(
        [Description("A category (Oil, Engine, Brakes, Tyres, Suspension, Electrical, AirConditioning, Cooling, Transmission, Steering, Body, Interior) or words such as 'oil change' or 'battery'.")] string category,
        CancellationToken cancellationToken) => tools.GetLastServiceAsync(category, cancellationToken);

    [KernelFunction("get_fuel_stats")]
    [Description("Fuel fills, litres, spend, average price per litre and km/L of this car, optionally between two dates.")]
    public Task<string> GetFuelStatsAsync(
        [Description("First day as yyyy-MM-dd, or empty for all history.")] string? from,
        [Description("Last day as yyyy-MM-dd, or empty for today.")] string? to,
        CancellationToken cancellationToken) =>
        tools.GetFuelStatsAsync(Day(from), Day(to), cancellationToken);

    private static DateOnly? Day(string? text) => DateOnly.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : null;
}
