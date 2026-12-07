namespace Jarvis.Domain.Conversations;

/// <summary>One message of a <see cref="Conversation"/>; JARVIS's points to its run, whose tool calls are its action card.</summary>
public sealed class ConversationMessage
{
    private ConversationMessage()
    {
    }

    public Guid Id { get; private set; }

    public Guid ConversationId { get; private set; }

    public MessageRole Role { get; private set; }

    public string Text { get; private set; } = string.Empty;

    public Guid? RunId { get; private set; }

    public DateTimeOffset SentAt { get; private set; }

    /// <summary>Where it was said: <c>app</c>, <c>voice</c> or <c>desktop</c>.</summary>
    public string Channel { get; private set; } = DefaultChannel;

    /// <summary>The model that answered and the note when it was a fallback, so the history keeps them.</summary>
    public string? Model { get; private set; }

    public string? FallbackNote { get; private set; }

    public const string DefaultChannel = "app";

    internal static ConversationMessage Create(Guid conversationId, MessageRole role, string text, Guid? runId, TimeProvider time, string channel = DefaultChannel, string? model = null, string? fallbackNote = null)
    {
        var now = time.GetUtcNow();
        return new ConversationMessage
        {
            Id = Guid.CreateVersion7(now),
            ConversationId = conversationId,
            Role = role,
            Text = text,
            RunId = runId,
            SentAt = now,
            Channel = channel,
            Model = model is { Length: > 100 } ? model[..100] : model,
            FallbackNote = fallbackNote,
        };
    }
}
