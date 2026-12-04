using Jarvis.Application.Gateway;

namespace Jarvis.Application.Abstractions;

/// <summary>household-events 2.23: the gateway's tools for an automation, with a delegated token of the person it runs as; no model involved.</summary>
public interface IAutomationTools
{
    Task<IReadOnlyList<AutomationTool>> ListAsync(Guid userId, string reference, CancellationToken cancellationToken);

    Task<ToolOutcome> CallAsync(Guid userId, string tool, string? arguments, string reference, CancellationToken cancellationToken);

    /// <summary>Which source a tool name belongs to, or <c>null</c>.</summary>
    Task<ToolSource?> SourceOfAsync(string tool, CancellationToken cancellationToken);
}
