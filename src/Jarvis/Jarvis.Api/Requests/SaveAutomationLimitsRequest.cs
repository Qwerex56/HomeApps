namespace Jarvis.Api.Requests;

/// <param name="DailyBudgetUsd">What the server's model may cost a day; absent leaves the server's configuration in force.</param>
internal sealed record SaveAutomationLimitsRequest(int HouseholdDaily, int AccountDaily, int TimeoutSeconds, decimal? DailyBudgetUsd);
