using System.Text.Json;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Gateway;

namespace Jarvis.Api.Tests;

/// <summary>The gateway's tools without a gateway: what is listed, what was called, and what a call answers.</summary>
internal sealed class FakeAutomationTools : IAutomationTools
{
    public List<AutomationTool> Tools { get; } = [];

    public List<(Guid User, string Tool, string? Arguments)> Calls { get; } = [];

    public Func<CancellationToken, Task<ToolOutcome>> Answer { get; set; } = _ => Task.FromResult(new ToolOutcome("done", false));

    public AutomationTool Add(string name, ToolSourceKind kind, bool readOnly = false, bool destructive = false, Guid? household = null)
    {
        var tool = new AutomationTool(name, name, null, JsonElement.Parse("""{"type":"object"}"""), readOnly, destructive, name.Split('_')[0], kind, household);
        Tools.Add(tool);
        return tool;
    }

    public Task<IReadOnlyList<AutomationTool>> ListAsync(Guid userId, string reference, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AutomationTool>>(Tools);

    public Task<ToolOutcome> CallAsync(Guid userId, string tool, string? arguments, string reference, CancellationToken cancellationToken)
    {
        Calls.Add((userId, tool, arguments));
        return Answer(cancellationToken);
    }

    public Task<ToolSource?> SourceOfAsync(string tool, CancellationToken cancellationToken) =>
        Task.FromResult(Tools.FirstOrDefault(t => t.Name == tool) is { } found
            ? new ToolSource(found.SourceName, found.SourceName, new Uri("http://source.test/mcp"), found.Kind)
            : null);
}
