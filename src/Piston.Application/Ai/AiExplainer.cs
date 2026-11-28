using Microsoft.Extensions.Logging;

namespace Piston.Application.Ai;

/// <summary>The AI's wording of facts, or why there is none (AI off or failing). Never an error for the caller.</summary>
public sealed record AiExplanation(string? Text, string? Notice)
{
    public bool AiUsed => Text is not null;
}

/// <summary>
/// "Explain these facts" for insights, the maintenance plan, the resale listing and the buyer assistant.
/// The facts are already complete without it; this only adds friendlier words when the model is reachable.
/// </summary>
public sealed class AiExplainer(IAiChatService ai, ILogger<AiExplainer> logger)
{
    public const string OffNotice = "AI explanations are switched off; the facts above are calculated by Piston.";

    public bool IsEnabled => ai.IsEnabled;

    public async Task<AiExplanation> ExplainAsync(string systemPrompt, string facts, CancellationToken cancellationToken, int maxTokens = 700)
    {
        if (!ai.IsEnabled)
        {
            return new AiExplanation(null, OffNotice);
        }

        try
        {
            var text = await ai.CompleteAsync(
                new AiChatRequest(systemPrompt, [new AiChatTurn(AiChatRole.User, facts)], MaxTokens: maxTokens), cancellationToken);
            return string.IsNullOrWhiteSpace(text) ? new AiExplanation(null, "The AI returned an empty answer.") : new AiExplanation(text.Trim(), null);
        }
        catch (AiUnavailableException ex)
        {
            logger.LogWarning(ex, "AI explanation unavailable");
            return new AiExplanation(null, ex.Message);
        }
    }
}
