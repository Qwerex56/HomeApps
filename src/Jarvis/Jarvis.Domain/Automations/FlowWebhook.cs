namespace Jarvis.Domain.Automations;

/// <param name="Body">Own content, sent as <c>content</c> beside the event; may hold expressions.</param>
public sealed record FlowWebhook(string Url, string? Body = null);
