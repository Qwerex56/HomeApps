namespace Jarvis.Api.Requests;

/// <param name="ExpectedUpdatedAt">The <c>updatedAt</c> of the automation as shown; a later save refuses the decision.</param>
public sealed record DecideAutomationRequest(bool Approve, string? Reason = null, DateTimeOffset? ExpectedUpdatedAt = null);
