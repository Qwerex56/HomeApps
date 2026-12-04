namespace Jarvis.Api.Requests;

/// <param name="Url">A public https address on the host the person approved.</param>
/// <param name="Secret">Signs the deliveries; without one the server makes it and answers it once.</param>
/// <param name="Scope"><c>account</c> or <c>household</c> (with <paramref name="HouseholdId"/>).</param>
/// <param name="EventTypes">Only these types; empty or missing for all.</param>
internal sealed record RegisterWebhookRequest(string? Url, string? Secret, string? Scope, Guid? HouseholdId, IReadOnlyList<string>? EventTypes);
