namespace Jarvis.Api.Requests;

internal sealed record DecisionRequest(bool Approve, bool Remember = false);
