namespace Jarvis.Domain.Automations;

public sealed record FlowNotify(IReadOnlyList<Guid> UserIds, string Title, string Body);
