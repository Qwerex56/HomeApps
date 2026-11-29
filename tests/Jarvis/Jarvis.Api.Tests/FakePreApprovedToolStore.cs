using Jarvis.Application.Abstractions;
using Jarvis.Domain.Settings;

namespace Jarvis.Api.Tests;

internal sealed class FakePreApprovedToolStore : IPreApprovedToolStore
{
    public List<UserPreApprovedTool> Items { get; } = [];

    public Task<bool> IsPreApprovedAsync(Guid userId, string toolName, CancellationToken cancellationToken) =>
        Task.FromResult(Items.Any(x => x.UserId == userId && x.ToolName == toolName));

    public Task<IReadOnlyList<UserPreApprovedTool>> ListAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<UserPreApprovedTool>>([.. Items.Where(x => x.UserId == userId)]);

    public Task AddAsync(Guid userId, string toolName, CancellationToken cancellationToken)
    {
        if (!Items.Any(x => x.UserId == userId && x.ToolName == toolName))
        {
            Items.Add(new UserPreApprovedTool(userId, toolName, DateTimeOffset.UtcNow));
        }

        return Task.CompletedTask;
    }

    public Task RemoveAsync(Guid userId, string toolName, CancellationToken cancellationToken)
    {
        Items.RemoveAll(x => x.UserId == userId && x.ToolName == toolName);
        return Task.CompletedTask;
    }

    public Task ForgetAsync(Guid userId, CancellationToken cancellationToken)
    {
        Items.RemoveAll(x => x.UserId == userId);
        return Task.CompletedTask;
    }
}
