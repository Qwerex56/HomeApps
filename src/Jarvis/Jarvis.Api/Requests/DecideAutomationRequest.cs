namespace Jarvis.Api.Requests;

public sealed record DecideAutomationRequest(bool Approve, string? Reason = null);
