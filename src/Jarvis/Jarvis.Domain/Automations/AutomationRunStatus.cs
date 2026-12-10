namespace Jarvis.Domain.Automations;

public enum AutomationRunStatus
{
    Succeeded,
    Failed,
    Skipped,
    Rejected,

    /// <summary>One branch of a flow failed while another one did its work (2.3).</summary>
    PartialFailure,
}
