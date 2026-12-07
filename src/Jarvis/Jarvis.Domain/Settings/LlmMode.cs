namespace Jarvis.Domain.Settings;

/// <summary>Where a household's or an account's model lives; <see cref="Desktop"/> is a member's own computer (household) or the person's (account).</summary>
public enum LlmMode
{
    ServerDefault,
    ExternalProvider,
    Desktop,
}
