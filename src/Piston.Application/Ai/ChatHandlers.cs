using System.Text.Json;
using FluentValidation;
using Microsoft.Extensions.Logging;
using Piston.Application.Common;
using Piston.Application.Costs;
using Piston.Application.Jobs;
using Piston.Application.Records;
using Piston.Domain.Ai;
using Piston.Domain.Jobs;
using Piston.Domain.Knowledge;
using Piston.Domain.Records;

namespace Piston.Application.Ai;

/// <param name="ConversationId">Continue a conversation; null = start a new one.</param>
/// <param name="VehicleId">Ask about one car (search its records first); null = all the owner's cars.</param>
public sealed record AskAiCommand(Guid? ConversationId, Guid? VehicleId, string Question);

/// <summary>A source shown as a chip under an answer. <see cref="Ref"/> is the tag the model cited ("S2").</summary>
public sealed record AiSourceDto(
    string Ref, string Title, KnowledgeScope Scope, KnowledgeSourceType SourceType, Guid? SourceId, Guid? VehicleId, string Snippet, int? PageNumber)
{
    public static AiSourceDto From(string tag, KnowledgeHit h) => new(
        tag, h.Title, h.Scope, h.SourceType, h.SourceId, h.VehicleId, h.Content.Length > 300 ? h.Content[..300] + "…" : h.Content, h.PageNumber);
}

/// <param name="AiUsed">False = the model was off or failed; <see cref="Answer"/> then lists the matching sources.</param>
/// <param name="Notice">Why the AI was not used, safe to show.</param>
public sealed record AiAnswerDto(
    Guid ConversationId, string Answer, IReadOnlyList<AiSourceDto> Sources, IReadOnlyList<string> ToolsUsed, bool AiUsed, string? Notice, DateTimeOffset At);

public sealed record ListAiConversationsQuery(int Take = 30);

public sealed record GetAiConversationQuery(Guid ConversationId);

public sealed record AiConversationSummaryDto(Guid Id, Guid? VehicleId, string Title, DateTimeOffset UpdatedAt);

public sealed record AiMessageDto(Guid Id, AiMessageRole Role, string Content, IReadOnlyList<AiSourceDto> Sources, DateTimeOffset CreatedAt);

public sealed record AiConversationDto(Guid Id, Guid? VehicleId, string Title, IReadOnlyList<AiMessageDto> Messages);

public sealed record GetAiStatusQuery;

/// <param name="ChatEnabled">A Groq key is configured and AI is switched on.</param>
/// <param name="SearchMode">"vector" with the embedding model, otherwise "keyword" (full-text).</param>
public sealed record AiStatusDto(bool ChatEnabled, bool EmbeddingsAvailable, string SearchMode);

/// <summary>Queues an IndexRecord job for every fuel, service and expense record of the owner (e.g. history entered before Phase 6).</summary>
public sealed record ReindexRecordsCommand;

public sealed class AskAiValidator : AbstractValidator<AskAiCommand>
{
    public const int MaxQuestionLength = 2000;

    public AskAiValidator() => RuleFor(x => x.Question).NotEmpty().MaximumLength(MaxQuestionLength);
}

/// <summary>
/// Vehicle chat with RAG. 1) retrieve the closest chunks of the owner's records (that car first) and the
/// global guides; 2) give the model the car's calculated numbers, the numbered sources and the VehicleData
/// functions, with the rule "answer only from context, cite sources"; 3) keep only the sources the answer cites;
/// 4) save both turns. With the AI off or failing, the owner still gets the matching sources.
/// </summary>
public sealed class AskAiHandler(
    IValidator<AskAiCommand> validator,
    ICurrentUser currentUser,
    IVehicleRepository vehicles,
    IAiConversationRepository conversations,
    KnowledgeRetriever retriever,
    IAiChatService ai,
    VehicleDataToolsFactory toolsFactory,
    ICostSummaryService costs,
    IUnitOfWork unitOfWork,
    IClock clock,
    ILogger<AskAiHandler> logger) : ICommandHandler<AskAiCommand, Result<AiAnswerDto>>
{
    public const int SourceCount = 6;
    public const int HistoryTurns = 8;
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<Result<AiAnswerDto>> HandleAsync(AskAiCommand c, CancellationToken cancellationToken = default)
    {
        if (await validator.ValidateToErrorAsync(c, cancellationToken) is { } error)
        {
            return error;
        }

        var owner = currentUser.UserId;
        AiConversation? conversation = null;
        if (c.ConversationId is { } id)
        {
            conversation = await conversations.GetForOwnerAsync(id, owner, cancellationToken);
            if (conversation is null)
            {
                return Error.NotFound("Conversation");
            }
        }

        var vehicleId = conversation is null ? c.VehicleId : conversation.VehicleId;
        var vehicle = vehicleId is { } vid ? await vehicles.GetForOwnerAsync(vid, owner, cancellationToken) : null;
        if (vehicleId is not null && vehicle is null)
        {
            return Error.NotFound("Vehicle");
        }

        var question = c.Question.Trim();
        var hits = await retriever.FindAsync(question, owner, vehicle?.Id, includeGlobal: true, vehicle?.Make, SourceCount, cancellationToken);
        var summary = vehicle is null ? null : await costs.GetAsync(owner, vehicle.Id, cancellationToken);
        var tools = vehicle is null ? null : toolsFactory.Create(owner, vehicle);

        var context = $"""
            CONTEXT
            Today: {clock.Today:yyyy-MM-dd}
            {(vehicle is null ? "Question about all of the owner's cars (no single car chosen)." : AiPrompts.DescribeVehicle(vehicle, summary))}
            Sources:
            {AiPrompts.NumberedSources(hits, "S")}
            """;
        var turns = (conversation?.Messages ?? [])
            .TakeLast(HistoryTurns)
            .Select(m => new AiChatTurn(m.Role == AiMessageRole.User ? AiChatRole.User : AiChatRole.Assistant, m.Content))
            .Append(new AiChatTurn(AiChatRole.User, $"{context}\nQuestion: {question}"))
            .ToList();

        string answer;
        string? notice = null;
        var aiUsed = false;
        if (!ai.IsEnabled)
        {
            notice = "The AI assistant is switched off.";
            answer = AiPrompts.Fallback(notice, hits);
        }
        else
        {
            try
            {
                answer = AiPrompts.NormaliseCitations((await ai.CompleteAsync(new AiChatRequest(AiPrompts.VehicleChat, turns, tools), cancellationToken)).Trim());
                aiUsed = true;
            }
            catch (AiUnavailableException ex)
            {
                logger.LogWarning(ex, "AI chat unavailable");
                notice = ex.Message;
                answer = AiPrompts.Fallback(ex.Message, hits);
            }
        }

        // Show what the answer cites; without the AI, every match is shown (the answer lists them).
        var cited = AiPrompts.CitedNumbers(answer, "S");
        var sources = hits
            .Select((h, i) => (Hit: h, Number: i + 1))
            .Where(x => !aiUsed || cited.Contains(x.Number))
            .Select(x => AiSourceDto.From($"S{x.Number}", x.Hit))
            .ToList();

        var now = clock.UtcNow;
        if (conversation is null)
        {
            conversation = new AiConversation(owner, vehicle?.Id, question.Length > 80 ? question[..80] + "…" : question);
            conversations.Add(conversation);
        }

        conversation.AddMessage(AiMessageRole.User, question, null, now);
        conversation.AddMessage(AiMessageRole.Assistant, answer, JsonSerializer.Serialize(sources, Json), now);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new AiAnswerDto(conversation.Id, answer, sources, tools?.Used.Distinct().ToList() ?? [], aiUsed, notice, now);
    }
}

public sealed class ListAiConversationsHandler(ICurrentUser currentUser, IAiConversationRepository conversations)
    : IQueryHandler<ListAiConversationsQuery, Result<IReadOnlyList<AiConversationSummaryDto>>>
{
    public async Task<Result<IReadOnlyList<AiConversationSummaryDto>>> HandleAsync(ListAiConversationsQuery q, CancellationToken cancellationToken = default)
    {
        var list = await conversations.ListForOwnerAsync(currentUser.UserId, Math.Clamp(q.Take, 1, 100), cancellationToken);
        return Result<IReadOnlyList<AiConversationSummaryDto>>.Success(
            list.Select(c => new AiConversationSummaryDto(c.Id, c.VehicleId, c.Title, c.UpdatedAt)).ToList());
    }
}

public sealed class GetAiConversationHandler(ICurrentUser currentUser, IAiConversationRepository conversations)
    : IQueryHandler<GetAiConversationQuery, Result<AiConversationDto>>
{
    public async Task<Result<AiConversationDto>> HandleAsync(GetAiConversationQuery q, CancellationToken cancellationToken = default)
    {
        var c = await conversations.GetForOwnerAsync(q.ConversationId, currentUser.UserId, cancellationToken);
        if (c is null)
        {
            return Error.NotFound("Conversation");
        }

        return new AiConversationDto(c.Id, c.VehicleId, c.Title, c.Messages
            .OrderBy(m => m.CreatedAt)
            .Select(m => new AiMessageDto(m.Id, m.Role, m.Content, ReadSources(m.SourcesJson), m.CreatedAt))
            .ToList());
    }

    private static IReadOnlyList<AiSourceDto> ReadSources(string? json) =>
        string.IsNullOrWhiteSpace(json) ? [] : JsonSerializer.Deserialize<List<AiSourceDto>>(json, AskAiHandler.Json) ?? [];
}

public sealed class GetAiStatusHandler(IAiChatService ai, IEmbeddingService embeddings) : IQueryHandler<GetAiStatusQuery, Result<AiStatusDto>>
{
    public Task<Result<AiStatusDto>> HandleAsync(GetAiStatusQuery q, CancellationToken cancellationToken = default) =>
        Task.FromResult<Result<AiStatusDto>>(new AiStatusDto(ai.IsEnabled, embeddings.IsAvailable, embeddings.IsAvailable ? "vector" : "keyword"));
}

public sealed class ReindexRecordsHandler(
    ICurrentUser currentUser, IVehicleRepository vehicles, IRecordRepository records, JobScheduler scheduler, IUnitOfWork unitOfWork)
    : ICommandHandler<ReindexRecordsCommand, Result<int>>
{
    public async Task<Result<int>> HandleAsync(ReindexRecordsCommand c, CancellationToken cancellationToken = default)
    {
        var owner = currentUser.UserId;
        var jobs = new List<ProcessingJob>();
        foreach (var car in await vehicles.ListForOwnerAsync(owner, cancellationToken))
        {
            IEnumerable<(string Type, Guid Id)> all =
            [
                .. (await records.ListFuelAsync(car.Id, cancellationToken)).Select(r => (nameof(FuelEntry), r.Id)),
                .. (await records.ListServicesAsync(car.Id, cancellationToken)).Select(r => (nameof(ServiceRecord), r.Id)),
                .. (await records.ListExpensesAsync(car.Id, cancellationToken)).Select(r => (nameof(Expense), r.Id)),
            ];
            jobs.AddRange(all.Select(r => scheduler.Add(owner, JobType.IndexRecord, new IndexRecordPayload(car.Id, r.Type, r.Id))));
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        foreach (var job in jobs)
        {
            await scheduler.StartAsync(job, cancellationToken);
        }

        return jobs.Count;
    }
}
