namespace HomeApps.Contracts.Auth;

/// <summary>household-events 2.17: a connected app's session ended; whatever it still receives stops at once.</summary>
public sealed record AppSessionRevoked(Guid SessionId, Guid UserId, string ClientId, DateTimeOffset RevokedAt) : IIntegrationEvent;
