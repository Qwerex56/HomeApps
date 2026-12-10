namespace Jarvis.Domain.Settings;

/// <summary>
/// automations 2.18, A8: the server Owner's limits of "Ask Jarvis" blocks. The defaults are provisional until measured on
/// the server's model (docs/jarvis-automation-benchmark.md).
/// </summary>
/// <param name="DailyBudgetUsd">What the server's model may cost a day; <c>null</c> leaves <c>Jarvis:DailyBudgetUsd</c> in force.</param>
public sealed record AutomationJarvisLimits(int HouseholdDaily, int AccountDaily, int TimeoutSeconds, decimal? DailyBudgetUsd)
{
    public const int DefaultHouseholdDaily = 50;
    public const int DefaultAccountDaily = 20;
    public const int DefaultTimeoutSeconds = 30;
    public const int MaxDaily = 10_000;
    public const int MinTimeoutSeconds = 5;

    /// <summary>A whole run has 60 s (2.34).</summary>
    public const int MaxTimeoutSeconds = 60;

    public const decimal MaxBudgetUsd = 100_000;

    public static AutomationJarvisLimits Default { get; } = new(DefaultHouseholdDaily, DefaultAccountDaily, DefaultTimeoutSeconds, null);

    public bool IsValid() =>
        HouseholdDaily is >= 0 and <= MaxDaily && AccountDaily is >= 0 and <= MaxDaily
        && TimeoutSeconds is >= MinTimeoutSeconds and <= MaxTimeoutSeconds && DailyBudgetUsd is null or (>= 0 and <= MaxBudgetUsd);
}
