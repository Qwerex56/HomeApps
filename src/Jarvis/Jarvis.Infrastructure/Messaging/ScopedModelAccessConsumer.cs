using HomeApps.Contracts.Accounts;
using HomeApps.Contracts.Households;
using Jarvis.Application.Abstractions;
using MassTransit;

namespace Jarvis.Infrastructure.Messaging;

/// <summary>
/// jarvis-model-per-scope 2.13: a household stops using a member's computer when the member leaves, drops to Guest, the
/// household is archived or the account is disabled; a disabled account's connection is evicted too.
/// </summary>
public sealed class ScopedModelAccessConsumer(IScopedModelCleanup cleanup, IDesktopPresence presence)
    : IConsumer<MemberLeft>, IConsumer<MemberRoleChanged>, IConsumer<HouseholdArchived>, IConsumer<UserDisabled>
{
    public Task Consume(ConsumeContext<MemberLeft> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return cleanup.ReleaseDesktopAsync(context.Message.HouseholdId, context.Message.UserId, context.CancellationToken);
    }

    public Task Consume(ConsumeContext<MemberRoleChanged> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Message.NewRole < HouseholdRole.Member
            ? cleanup.ReleaseDesktopAsync(context.Message.HouseholdId, context.Message.UserId, context.CancellationToken)
            : Task.CompletedTask;
    }

    public Task Consume(ConsumeContext<HouseholdArchived> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return cleanup.ReleaseDesktopAsync(context.Message.HouseholdId, null, context.CancellationToken);
    }

    public async Task Consume(ConsumeContext<UserDisabled> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        await cleanup.ReleaseDesktopAsync(null, context.Message.UserId, context.CancellationToken);
        presence.Evict(context.Message.UserId);
    }
}
