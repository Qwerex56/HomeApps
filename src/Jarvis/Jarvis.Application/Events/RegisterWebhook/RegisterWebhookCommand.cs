using HomeApps.BuildingBlocks.Application.Messaging;
using Jarvis.Application.Abstractions;

namespace Jarvis.Application.Events.RegisterWebhook;

/// <summary>household-events 2.13, 2.15: a connected app with the webhook consent registers an address on the approved host.</summary>
public sealed record RegisterWebhookCommand(
    Guid UserId, string ClientId, ExternalGrant Grant, string? ApprovedHost, string? Url, string? Secret, string? Scope,
    Guid? HouseholdId, IReadOnlyList<string>? EventTypes) : ICommand<WebhookView>;
