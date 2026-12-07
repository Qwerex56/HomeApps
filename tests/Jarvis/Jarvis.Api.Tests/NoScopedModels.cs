using Jarvis.Application.Abstractions;

namespace Jarvis.Api.Tests;

/// <summary>Nobody has a model of their own: nothing to clean up.</summary>
internal sealed class NoScopedModels : IScopedModelCleanup
{
    public Task ForgetUserAsync(Guid userId, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task ReleaseDesktopAsync(Guid? householdId, Guid? userId, CancellationToken cancellationToken) => Task.CompletedTask;
}
