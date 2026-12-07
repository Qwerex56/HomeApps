using FluentResults;

namespace Jarvis.Domain.Conversations;

/// <summary>
/// A person's own conversation with JARVIS in the app (jarvis-v1.md 2.4). Only its owner sees it, the server's Owner too
/// cannot. The title comes from the first message until the person names it. A household satellite's conversation
/// (owner = the device) names its household: what a room heard is kept only for a week (jarvis-satellites.md S4).
/// </summary>
public sealed class Conversation
{
    public const string DefaultTitle = "Nowa rozmowa";
    public const int TitleLength = 80;

    private Conversation()
    {
    }

    public Guid Id { get; private set; }

    public Guid OwnerId { get; private set; }

    public string Title { get; private set; } = DefaultTitle;

    /// <summary>The satellite's household; <c>null</c> for a person's own conversation.</summary>
    public Guid? HouseholdId { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    public DateTimeOffset LastActivityAt { get; private set; }

    public static Conversation Start(Guid ownerId, string? title, TimeProvider time, Guid? householdId = null)
    {
        ArgumentNullException.ThrowIfNull(time);
        var now = time.GetUtcNow();
        return new Conversation
        {
            Id = Guid.CreateVersion7(now),
            OwnerId = ownerId,
            HouseholdId = householdId,
            Title = string.IsNullOrWhiteSpace(title) ? DefaultTitle : Shorten(title),
            StartedAt = now,
            LastActivityAt = now,
        };
    }

    public bool IsOwnedBy(Guid userId) => OwnerId == userId;

    /// <summary>2.14: the person names the conversation; from now on the first words are not used as title.</summary>
    public Result Rename(string? newTitle)
    {
        var title = newTitle?.Trim().ReplaceLineEndings(" ");
        if (string.IsNullOrEmpty(title) || title.Length > TitleLength)
        {
            return Result.Fail(ConversationErrors.TitleInvalid);
        }

        Title = title;
        return Result.Ok();
    }

    /// <summary>The person wrote: the conversation moves up the list, and an unnamed one takes the first words as title.</summary>
    public ConversationMessage Write(string text, TimeProvider time, string channel = ConversationMessage.DefaultChannel)
    {
        ArgumentNullException.ThrowIfNull(time);
        if (Title == DefaultTitle)
        {
            Title = Shorten(text);
        }

        LastActivityAt = time.GetUtcNow();
        return ConversationMessage.Create(Id, MessageRole.Person, text, null, time, channel);
    }

    public ConversationMessage Answer(string text, Guid? runId, TimeProvider time, string channel = ConversationMessage.DefaultChannel, string? model = null, string? fallbackNote = null)
    {
        ArgumentNullException.ThrowIfNull(time);
        LastActivityAt = time.GetUtcNow();
        return ConversationMessage.Create(Id, MessageRole.Assistant, text, runId, time, channel, model, fallbackNote);
    }

    private static string Shorten(string text)
    {
        var line = text.Trim().ReplaceLineEndings(" ");
        return line.Length <= TitleLength ? line : string.Concat(line.AsSpan(0, TitleLength - 1), "…");
    }
}
