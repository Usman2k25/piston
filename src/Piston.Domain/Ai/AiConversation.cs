using Piston.Domain.Common;

namespace Piston.Domain.Ai;

public enum AiMessageRole
{
    User,
    Assistant,
}

/// <summary>A chat thread with the AI assistant, optionally about one car.</summary>
public sealed class AiConversation : Entity, IOwned
{
    private readonly List<AiMessage> _messages = [];

    private AiConversation()
    {
        Title = null!;
    }

    public AiConversation(Guid ownerId, Guid? vehicleId, string title)
    {
        OwnerId = Guard.NotEmpty(ownerId, "Owner");
        VehicleId = vehicleId;
        Title = Guard.Required(title, "Title", 200);
    }

    public Guid OwnerId { get; private set; }

    public Guid? VehicleId { get; private set; }

    public string Title { get; private set; }

    public IReadOnlyList<AiMessage> Messages => _messages;

    public AiMessage AddMessage(AiMessageRole role, string content, string? sourcesJson, DateTimeOffset now)
    {
        var message = new AiMessage(Id, role, content, sourcesJson);
        _messages.Add(message);
        Touch(now);
        return message;
    }
}

/// <summary>One turn in a conversation. Assistant messages keep the sources they quoted (JSON).</summary>
public sealed class AiMessage : Entity
{
    private AiMessage()
    {
        Content = null!;
    }

    internal AiMessage(Guid conversationId, AiMessageRole role, string content, string? sourcesJson)
    {
        ConversationId = conversationId;
        Role = role;
        Content = Guard.Required(content, "Message", 20_000);
        SourcesJson = sourcesJson;
    }

    public Guid ConversationId { get; private set; }

    public AiMessageRole Role { get; private set; }

    public string Content { get; private set; }

    public string? SourcesJson { get; private set; }
}
