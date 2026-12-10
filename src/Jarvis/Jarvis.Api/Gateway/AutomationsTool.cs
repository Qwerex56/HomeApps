using System.Text;
using System.Text.Json;
using HomeApps.BuildingBlocks.Mcp;
using Jarvis.Application.Automations;
using Jarvis.Application.Automations.FindManual;
using Jarvis.Application.Automations.RunManual;
using Jarvis.Application.Gateway;
using Jarvis.Application.ToolCalls.CheckRun;
using Jarvis.Application.ToolCalls.RecordCall;
using Jarvis.Domain.Automations;
using Jarvis.Infrastructure.Automations;
using MediatR;
using ModelContextProtocol.Protocol;

namespace Jarvis.Api.Gateway;

/// <summary>
/// <c>automations_run</c> (automations 2.7, 2.8): runs a manual automation for the person who asks, under the same rules as
/// the app's button. Never for an automation itself, so flows cannot start flows this way.
/// </summary>
internal sealed class AutomationsTool(Caller caller, ISender sender, AutomationExecutor executor, IHouseholdCeilings ceilings)
{
    public const string Name = "automations_run";

    private static readonly JsonElement Schema = JsonElement.Parse("""
        {"type":"object","properties":{
          "automationId":{"type":"string","description":"The automation's id, when known."},
          "name":{"type":"string","description":"Otherwise its name."},
          "householdId":{"type":"string","description":"The household's id (as my_households shows it), to tell apart equal names."},
          "inputs":{"type":"object","description":"The parameters the automation asks for."}
        }}
        """);

    public static Tool Definition { get; } = new()
    {
        Name = Name,
        Title = "Run an automation",
        Description = "Runs one of the person's manual automations (pass automationId or name) and says how it went.",
        InputSchema = Schema,
        Annotations = new ToolAnnotations { ReadOnlyHint = false, DestructiveHint = false, IdempotentHint = false, OpenWorldHint = false },
    };

    public async Task<CallToolResult> CallAsync(IDictionary<string, JsonElement>? arguments, CancellationToken cancellationToken)
    {
        if (caller.IsAutomationActor)
        {
            return ToolResult.Error("Automations cannot run automations.");
        }

        Guid? runId = caller.RunId;
        RunScope? scope = null;
        if (runId is { } id)
        {
            var checkedRun = await sender.Send(new CheckRunQuery(id, caller.UserId), cancellationToken);
            if (checkedRun.IsFailed)
            {
                return ToolResult.Error(ToolResult.Describe(checkedRun.Errors));
            }

            scope = checkedRun.Value;
        }

        var result = await RunAsync(arguments, scope, cancellationToken);
        if (runId is { } run)
        {
            await sender.Send(
                new RecordCallCommand(
                    run, caller.UserId, Name, arguments is null ? null : JsonSerializer.Serialize(arguments),
                    string.Join(" ", result.Content.OfType<TextContentBlock>().Select(c => c.Text)), result.IsError == true, false),
                cancellationToken);
        }

        return result;
    }

    private async Task<CallToolResult> RunAsync(
        IDictionary<string, JsonElement>? arguments, RunScope? scope, CancellationToken cancellationToken)
    {
        // A satellite, by its own token or by the run it speaks in, stays in its household: no account automations either.
        var satellite = scope is { Satellite: true } || caller.HouseholdClaim is not null;
        var only = caller.HouseholdClaim ?? (scope is { Satellite: true } ? scope.HouseholdId : null);
        if (satellite && only is null)
        {
            return ToolResult.Error("This assistant acts only in its own household.");
        }

        var found = await sender.Send(
            new FindManualQuery(
                caller.UserId, Id(arguments, "automationId"), Text(arguments, "name"), Id(arguments, "householdId"), only),
            cancellationToken);
        if (found.IsFailed)
        {
            return ToolResult.Error(ToolResult.Describe(found.Errors));
        }

        if (found.Value.HouseholdId is { } household)
        {
            var ceiling = await ceilings.GetAsync(household, cancellationToken);
            if (!ceiling.Enabled)
            {
                return ToolResult.Error("The household's JARVIS is switched off.");
            }

            if (ceiling.ReadOnly)
            {
                return ToolResult.Error("The household's JARVIS is read-only in this household: it can look, not change.");
            }
        }

        var inputs = arguments is not null && arguments.TryGetValue("inputs", out var given) && given.ValueKind == JsonValueKind.Object
            ? given.EnumerateObject().ToDictionary(p => p.Name, p => p.Value, StringComparer.Ordinal)
            : null;
        var ran = await executor.RunManualAsync(new RunManualCommand(caller.UserId, found.Value.Id, inputs, "jarvis", satellite), cancellationToken);
        return ran.IsFailed ? ToolResult.Error(ToolResult.Describe(ran.Errors)) : Answer(found.Value.Name, ran.Value);
    }

    private static CallToolResult Answer(string name, AutomationRunResultView run)
    {
        var text = new StringBuilder($"{name}: {run.Status}.");
        if (run.Error is not null)
        {
            text.Append(' ').Append(run.Error);
        }

        if (run.Outputs.Count > 0)
        {
            text.Append(" Outputs: ").Append(JsonSerializer.Serialize(run.Outputs, FlowDefinition.Json));
        }

        var result = ToolResult.Text(text.ToString());
        result.StructuredContent = JsonSerializer.SerializeToElement(new { status = run.Status, outputs = run.Outputs });
        return result;
    }

    private static Guid? Id(IDictionary<string, JsonElement>? arguments, string name) =>
        Guid.TryParse(Text(arguments, name), out var id) ? id : null;

    private static string? Text(IDictionary<string, JsonElement>? arguments, string name) =>
        arguments is not null && arguments.TryGetValue(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
