using Auth.Application.ConnectedApps;
using Auth.Domain.ConnectedApps;

namespace Auth.Api.ConnectedApps;

/// <summary>The consent screen's answer: the authorization request it was opened with, and the person's choice.</summary>
internal sealed record ConsentDecisionRequest(
    string? ResponseType,
    string? ClientId,
    string? RedirectUri,
    string? CodeChallenge,
    string? CodeChallengeMethod,
    string? Resource,
    string? State,
    bool Allow,
    bool EventsRead = false,
    bool EventsWebhook = false,
    bool EventsLocation = false,
    bool EventsAccount = false,
    IReadOnlyList<Guid>? EventsHouseholdIds = null,
    string? EventsWebhookHost = null)
{
    public EventGrant ToEventGrant() => new(
        EventsRead, EventsWebhook, EventsLocation, EventsAccount, [.. (EventsHouseholdIds ?? []).Distinct()],
        EventsWebhook ? EventsWebhookHost?.Trim().ToLowerInvariant() : null);

    public AuthorizationRequest ToRequest() =>
        new(ResponseType, ClientId, RedirectUri, CodeChallenge, CodeChallengeMethod, Resource, State);
}
