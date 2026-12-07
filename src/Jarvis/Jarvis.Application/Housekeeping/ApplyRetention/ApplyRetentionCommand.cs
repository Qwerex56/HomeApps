using HomeApps.BuildingBlocks.Application.Messaging;

namespace Jarvis.Application.Housekeeping.ApplyRetention;

/// <summary>
/// JV12: texts of runs and calls go after 7 days, whole rows after 30; what household satellites heard (their
/// conversations' messages) after 7 days too (S4). Run by a daily job.
/// </summary>
public sealed record ApplyRetentionCommand : ICommand
{
    public static readonly TimeSpan ContentLifetime = TimeSpan.FromDays(7);
    public static readonly TimeSpan RowLifetime = TimeSpan.FromDays(30);

    /// <summary>automations 2.36: a run goes only when it is older than 7 days and not among the newest 50 of its automation.</summary>
    public static readonly TimeSpan AutomationRunLifetime = TimeSpan.FromDays(7);
    public const int AutomationRunsKept = 50;
}
