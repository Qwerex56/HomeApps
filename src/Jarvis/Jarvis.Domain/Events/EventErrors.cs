using FluentResults;
using HomeApps.BuildingBlocks.Domain.Errors;

namespace Jarvis.Domain.Events;

public static class EventErrors
{
    public static Error InvalidQuery => new AppError(
        "jarvis.invalid_query", "The scope, household, event id or limit of the query is not valid.", ErrorKind.Validation);

    public static Error Forbidden => new AppError("jarvis.forbidden", "Only the app's own sign-in may use this.", ErrorKind.Forbidden);

    public static Error ConsentRequired => new AppError(
        "jarvis.events_consent_required", "The person did not allow this app to receive these events.", ErrorKind.Forbidden);

    public static Error ExternalPublishForbidden => new AppError(
        "jarvis.external_publish_forbidden", "Connected apps only read the bus.", ErrorKind.Forbidden);

    public static Error InvalidWebhookUrl => new AppError(
        "jarvis.invalid_webhook_url", "A webhook needs a public https address.", ErrorKind.Validation);

    public static Error WebhookHostMismatch => new AppError(
        "jarvis.webhook_host_mismatch", "The address is not on the host the person approved.", ErrorKind.Forbidden);

    public static Error WebhookLimit => new AppError("jarvis.webhook_limit", "The app has too many webhooks.", ErrorKind.Conflict);

    public static Error WebhookNotFound => new AppError("jarvis.webhook_not_found", "There is no such webhook.", ErrorKind.NotFound);

    /// <summary>Households' own code: someone who is not a member learns nothing about the household.</summary>
    public static Error HouseholdNotFound => new AppError("households.not_found", "There is no such household.", ErrorKind.NotFound);
}
