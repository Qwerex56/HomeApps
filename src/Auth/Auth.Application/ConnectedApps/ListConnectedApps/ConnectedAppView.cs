namespace Auth.Application.ConnectedApps.ListConnectedApps;

/// <param name="Id">The app's session; disconnecting ends it.</param>
public sealed record ConnectedAppView(Guid Id, string ClientId, string Name, DateTimeOffset ConnectedAt, DateTimeOffset LastUsedAt,
    bool EventsRead, bool EventsWebhook, bool EventsLocation, bool EventsAccount, IReadOnlyList<Guid> EventsHouseholdIds,
    string? EventsWebhookHost);
