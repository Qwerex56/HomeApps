using HomeApps.Contracts.Accounts;
using HomeApps.Contracts.Households;
using Jarvis.Application.Abstractions;
using MassTransit;

namespace Jarvis.Infrastructure.Events;

/// <summary>
/// household-events 2.3: when who may see what changes, the cached roles go and the streams concerned end at once,
/// without waiting for a token to expire.
/// </summary>
public sealed class StreamAccessConsumer(IHouseholdRoles roles, IEventStreamRegistry streams) :
    IConsumer<MemberJoined>,
    IConsumer<MemberLeft>,
    IConsumer<MemberRoleChanged>,
    IConsumer<OwnershipTransferred>,
    IConsumer<HouseholdArchived>,
    IConsumer<UserDisabled>,
    IConsumer<UserEnabled>,
    IConsumer<UserErased>
{
    public Task Consume(ConsumeContext<MemberJoined> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        roles.Forget(context.Message.HouseholdId);
        return Task.CompletedTask;
    }

    public Task Consume(ConsumeContext<MemberLeft> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return Changed(context.Message.HouseholdId, context.Message.UserId);
    }

    public Task Consume(ConsumeContext<MemberRoleChanged> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return Changed(context.Message.HouseholdId, context.Message.UserId);
    }

    public Task Consume(ConsumeContext<OwnershipTransferred> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var m = context.Message;
        roles.Forget(m.HouseholdId);
        streams.Evict(m.FromUserId);
        streams.Evict(m.ToUserId);
        return Task.CompletedTask;
    }

    /// <summary>Who was in it is not in the message, so every stream ends and is checked again on reconnect.</summary>
    public Task Consume(ConsumeContext<HouseholdArchived> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        roles.Forget(context.Message.HouseholdId);
        streams.EvictAll();
        return Task.CompletedTask;
    }

    public Task Consume(ConsumeContext<UserDisabled> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        streams.Block(context.Message.UserId);
        return Task.CompletedTask;
    }

    public Task Consume(ConsumeContext<UserEnabled> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        streams.Unblock(context.Message.UserId);
        return Task.CompletedTask;
    }

    public Task Consume(ConsumeContext<UserErased> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        streams.Block(context.Message.UserId);
        return Task.CompletedTask;
    }

    private Task Changed(Guid householdId, Guid userId)
    {
        roles.Forget(householdId);
        streams.Evict(userId);
        return Task.CompletedTask;
    }
}
