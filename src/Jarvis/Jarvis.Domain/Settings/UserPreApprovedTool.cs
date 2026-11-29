namespace Jarvis.Domain.Settings;

/// <summary>A tool the person chose to run without asking again ("Tak, nie pytaj więcej", spec 2.13): per person and tool.</summary>
public sealed class UserPreApprovedTool
{
    public Guid UserId { get; private set; }

    public string ToolName { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    private UserPreApprovedTool()
    {
    }

    public UserPreApprovedTool(Guid userId, string toolName, DateTimeOffset createdAt)
    {
        UserId = userId;
        ToolName = toolName;
        CreatedAt = createdAt;
    }
}
