using FluentResults;
using HomeApps.BuildingBlocks.Domain.Errors;

namespace Jarvis.Domain.Automations;

public static class AutomationErrors
{
    public static Error Invalid => new AppError("jarvis.invalid_automation", "The trigger, condition or actions are not valid.", ErrorKind.Validation);

    public static Error ActionNeverAllowed => new AppError("jarvis.action_never_allowed", "Automations never change accounts or households.", ErrorKind.Validation);

    public static Error ConfirmationRequired => new AppError("jarvis.confirmation_required", "These actions need a confirmation when saving.", ErrorKind.Conflict);

    public static Error AwaitingApproval => new AppError("jarvis.awaiting_approval", "An admin of the household has not approved this automation.", ErrorKind.Conflict);

    public static Error NotPendingApproval => new AppError("jarvis.not_pending_approval", "This automation does not wait for an approval.", ErrorKind.Conflict);

    public static Error ConcurrencyConflict => new AppError("concurrency.conflict", "The automation was changed meanwhile.", ErrorKind.Conflict);

    /// <summary>One bad node of a graph; the editor marks the block named by <c>nodeId</c>.</summary>
    public static Error InvalidNode(string? nodeId, string message)
    {
        var error = new AppError("jarvis.invalid_automation", message, ErrorKind.Validation);
        if (nodeId is not null)
        {
            error.Metadata.Add(AppError.NodeIdKey, nodeId);
        }

        return error;
    }

    public static Error InvalidInputs => new AppError("jarvis.invalid_inputs", "The parameters of the run are not valid.", ErrorKind.Validation);

    public static Error AutomationDisabled => new AppError("jarvis.automation_disabled", "This automation is switched off.", ErrorKind.Conflict);

    public static Error RateLimited => new AppError("jarvis.rate_limited", "This automation ran too often; try again in a minute.", ErrorKind.TooManyRequests);

    public static Error JarvisDailyLimit => new AppError("jarvis.jarvis_daily_limit", "The daily limit of Jarvis in automations is used up.", ErrorKind.TooManyRequests);

    public static Error SampleMutatingForbidden => new AppError("jarvis.sample_mutating_forbidden", "A sample is taken only with a tool that reads.", ErrorKind.Validation);

    public static Error ToolNotFound => new AppError("jarvis.tool_not_found", "There is no such tool here.", ErrorKind.NotFound);

    public static Error ToolUnreachable => new AppError("jarvis.tool_unreachable", "The tool did not answer.", ErrorKind.BadGateway);

    public static Error NotFound => new AppError("jarvis.automation_not_found", "There is no such automation.", ErrorKind.NotFound);
}
