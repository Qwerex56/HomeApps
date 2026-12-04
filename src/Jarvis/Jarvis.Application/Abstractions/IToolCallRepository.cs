using Jarvis.Domain.ToolCalls;

namespace Jarvis.Application.Abstractions;

public interface IToolCallRepository
{
    Task<ToolCall?> FindAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<ToolCall>> ListForRunAsync(Guid runId, CancellationToken cancellationToken);

    Task<IReadOnlyList<ToolCall>> ListForRunsAsync(IReadOnlyCollection<Guid> runIds, CancellationToken cancellationToken);

    Task<IReadOnlyList<ToolCall>> ListPendingForUserAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// The newest calls: without a household the person's own; in one, their own there and with
    /// <paramref name="automations"/> those of its automations.
    /// </summary>
    Task<IReadOnlyList<ToolCall>> ListLogAsync(Guid userId, Guid? householdId, bool automations, int limit, CancellationToken cancellationToken);

    void Add(ToolCall toolCall);
}
