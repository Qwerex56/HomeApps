using HomeApps.BuildingBlocks.Domain;

namespace Auth.Domain.Identities.Events;

/// <summary>household-events 2.17: a connected app's session was revoked, however it happened.</summary>
public sealed record AppSessionEnded(Guid IdentityId, Guid SessionId, string ClientId, DateTimeOffset At) : IDomainEvent;
