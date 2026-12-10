using System.Text.Json;
using System.Text.Json.Nodes;
using HomeApps.BuildingBlocks.Application.Abstractions;
using HomeApps.Contracts.Notifications;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Gateway;
using Jarvis.Domain.Automations;
using Jarvis.Domain.ToolCalls;

namespace Jarvis.Application.Automations;

/// <summary>
/// household-events 2.22, 2.23, 2.25, 2.29: carries out the actions of one run. Tools go through the gateway's checks and
/// are written to the action log with the automation's name; their effects reach people from the owner of the resource.
/// </summary>
internal sealed class ActionExecutor(
    IAutomationTools tools, IAutomationWebhooks webhooks, IHouseholdCeilings ceilings, IHouseholdRoles roles,
    IToolCallRepository calls, IAutomationThrottle throttle, IEventBus bus, TimeProvider time)
{
    private const string ReadOnlyHousehold = "Automatyzacje w tym domu nie mogą zmieniać (ustawienie domu).";

    /// <summary>2.35: what a dry run says of a step that would change something.</summary>
    public const string DrySkip = "pominięto (próba)";

    public async Task<(AutomationRunStatus Status, string? Summary, string? Error, JsonObject? Data)> RunAsync(
        Automation automation, IReadOnlyList<FlowAction> actions, AutomationSignal signal, HouseholdCeiling? ceiling,
        TimeSpan timeout, CancellationToken cancellationToken, bool dryRun = false)
    {
        var done = new List<string>();
        var skipped = new List<string>();
        var errors = new List<string>();
        JsonObject? data = null;
        using var limit = new CancellationTokenSource(timeout, time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, limit.Token);
        IReadOnlyList<AutomationTool>? listed = null;
        try
        {
            foreach (var action in actions)
            {
                if (dryRun && action.Kind != FlowAction.McpTool)
                {
                    skipped.Add(DrySkip);
                    continue;
                }

                switch (action.Kind)
                {
                    case FlowAction.Notification:
                        data = await NotifyAsync(automation, action.Notify!, signal, done, errors, linked.Token);
                        break;
                    case FlowAction.WebhookCall:
                        data = await WebhookAsync(automation, action.Webhook!, signal, ceiling, done, skipped, errors, linked.Token);
                        break;
                    default:
                        listed ??= await tools.ListAsync(automation.EffectiveUserId, Reference(automation), linked.Token);
                        data = await ToolAsync(automation, action, listed, ceiling, signal.Satellite, dryRun, done, skipped, errors, linked.Token);
                        break;
                }
            }
        }
        catch (OperationCanceledException) when (limit.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            errors.Add($"Przekroczono limit czasu ({timeout.TotalSeconds:0} s).");
        }
        catch (Exception exception) when (exception is HttpRequestException or HouseholdRolesUnavailableException)
        {
            errors.Add(exception.Message);
        }

        var status = errors.Count > 0 ? AutomationRunStatus.Failed
            : skipped.Count > 0 ? AutomationRunStatus.Skipped
            : AutomationRunStatus.Succeeded;
        return (status, Joined(done.Concat(skipped)), Joined(errors), data);
    }

    /// <summary>
    /// automations 2.17, 2.29: a tool Jarvis asks for, under every check, log and brake of an action. A household named by
    /// the model is dropped: the flow's own household (or, in an account's flow, that account) is the only one reached.
    /// </summary>
    /// <returns>What to tell the model, and the line for the step's summary.</returns>
    public async Task<(string Answer, string? Note)> CallForJarvisAsync(
        Automation automation, AutomationTool tool, string arguments, IReadOnlyList<AutomationTool> offered, HouseholdCeiling? ceiling,
        bool satellite, bool dryRun, CancellationToken cancellationToken)
    {
        JsonObject? parsed;
        try
        {
            parsed = JsonNode.Parse(string.IsNullOrWhiteSpace(arguments) ? "{}" : arguments) as JsonObject;
        }
        catch (JsonException)
        {
            parsed = null;
        }

        if (parsed is null)
        {
            return ("Błąd: argumenty muszą być obiektem JSON.", null);
        }

        foreach (var name in parsed.Select(p => p.Key).Where(FlowAction.IsHouseholdKey).ToList())
        {
            parsed.Remove(name);
        }

        if (automation.HouseholdId is null && tool.Kind == ToolSourceKind.HomeMix)
        {
            parsed["household"] = FlowAction.MyAccount;
        }

        var done = new List<string>();
        var skipped = new List<string>();
        var errors = new List<string>();
        var data = await ToolAsync(
            automation, new FlowAction(FlowAction.McpTool, tool.Name, JsonSerializer.SerializeToElement(parsed)), offered, ceiling,
            satellite, dryRun, done, skipped, errors, cancellationToken);
        var note = Joined(done.Concat(skipped).Concat(errors));
        return (data is null ? $"Błąd: {note}" : data["result"]?.ToJsonString() ?? "null", note);
    }

    private async Task<JsonObject?> NotifyAsync(
        Automation automation, FlowNotify notify, AutomationSignal signal, List<string> done, List<string> errors,
        CancellationToken cancellationToken)
    {
        var recipients = new List<Guid>();
        foreach (var userId in notify.UserIds.Distinct())
        {
            if (automation.HouseholdId is { } household
                ? await roles.GetRoleAsync(household, userId, cancellationToken) is not null
                : userId == automation.AuthorUserId)
            {
                recipients.Add(userId);
            }
        }

        if (recipients.Count == 0)
        {
            errors.Add("Nie ma już komu wysłać powiadomienia.");
            return null;
        }

        await bus.PublishAsync(
            new NotificationRequested(
                recipients, "jarvis", "automation", notify.Title, notify.Body, AutomationNotices.Url(automation), automation.HouseholdId,
                AutomationTag.Of(automation.Id, signal.Depth + 1)),
            cancellationToken);
        done.Add("Wysłano powiadomienie");
        return new JsonObject { ["sent"] = true };
    }

    private async Task<JsonObject?> WebhookAsync(
        Automation automation, FlowWebhook webhook, AutomationSignal signal, HouseholdCeiling? ceiling,
        List<string> done, List<string> skipped, List<string> errors, CancellationToken cancellationToken)
    {
        if (ceiling is { AutomationsCanChange: false })
        {
            skipped.Add($"Pominięto webhook: {ReadOnlyHousehold}");
            return null;
        }

        if (!throttle.TryChange(automation.Id, $"webhook:{webhook.Url}"))
        {
            skipped.Add("Pominięto webhook: wysłany przed chwilą.");
            return null;
        }

        var body = JsonSerializer.Serialize(
            new
            {
                automationId = automation.Id,
                automationName = automation.Name,
                content = webhook.Body,
                @event = new { id = signal.EventId, source = signal.Source, type = signal.Type, summary = signal.Summary, occurredAt = signal.OccurredAt, data = signal.Data },
            },
            FlowDefinition.Json);
        if (await webhooks.PostAsync(new Uri(webhook.Url), body, cancellationToken) is { } error)
        {
            errors.Add($"Webhook: {error}");
            return null;
        }

        done.Add("Wysłano webhook");
        return new JsonObject { ["status"] = "sent" };
    }

    private async Task<JsonObject?> ToolAsync(
        Automation automation, FlowAction action, IReadOnlyList<AutomationTool> listed, HouseholdCeiling? ceiling, bool satellite, bool dryRun,
        List<string> done, List<string> skipped, List<string> errors, CancellationToken cancellationToken)
    {
        var tool = listed.FirstOrDefault(t => t.Name == action.Tool);
        if (tool is null)
        {
            errors.Add($"Narzędzie {action.Tool} jest niedostępne.");
            return null;
        }

        if (tool is { Kind: ToolSourceKind.Core, ReadOnly: false } || !ToolScope.Fits(automation.HouseholdId, tool, action))
        {
            errors.Add($"Narzędzia {tool.Name} automatyzacja nie może użyć.");
            return null;
        }

        if (satellite && tool.OnComputer)
        {
            errors.Add($"Narzędzie {tool.Name} działa na komputerze osoby i nie jest dostępne z satelity.");
            return null;
        }

        if (dryRun && !tool.ReadOnly)
        {
            skipped.Add(DrySkip);
            return null;
        }

        // 2.23, 2.25: the switches of every household concerned: the automation's own and the one the call goes to.
        var own = FlowDefinition.IsOwnAccountTool(action, _ => tool.Kind == ToolSourceKind.HomeMix);
        if (own && automation.EffectiveUserId != automation.AuthorUserId)
        {
            errors.Add($"Narzędzia {tool.Name} na „moim koncie” automatyzacja nie może użyć z cudzymi prawami.");
            return null;
        }

        var target = tool.HouseholdId ?? (Guid.TryParse(action.ArgumentHousehold(), out var named) ? named : (Guid?)null);
        var source = new ToolSource(tool.SourceName, tool.SourceName, new Uri("http://source.invalid"), tool.Kind);
        var applying = new List<HouseholdCeiling>();
        if (ceiling is not null)
        {
            applying.Add(ceiling);
        }

        if (target is { } other && other != automation.HouseholdId)
        {
            applying.Add(await ceilings.GetAsync(other, cancellationToken));
        }

        if (applying.Any(c => !c.AllowsForAutomation(source, tool.ReadOnly)))
        {
            skipped.Add(applying.Any(c => !tool.ReadOnly && !c.AutomationsCanChange)
                ? $"Pominięto {tool.Name}: {ReadOnlyHousehold}"
                : $"Pominięto {tool.Name}: dom nie pozwala na to źródło.");
            return null;
        }

        var arguments = Arguments(automation.HouseholdId, action, tool);
        if (!tool.ReadOnly && !throttle.TryChange(automation.Id, $"{tool.Name}:{arguments}"))
        {
            skipped.Add($"Pominięto {tool.Name}: wykonane przed chwilą.");
            return null;
        }

        ToolOutcome outcome;
        try
        {
            outcome = await tools.CallAsync(automation.EffectiveUserId, tool.Name, arguments, Reference(automation), cancellationToken);
        }
        catch (OperationCanceledException)
        {
            Log(automation, tool, arguments, "Przekroczono limit czasu.", true, own);
            throw;
        }

        Log(automation, tool, arguments, outcome.Text, outcome.Failed, own);
        if (outcome.Failed)
        {
            errors.Add($"{tool.Name}: {outcome.Text}");
            return null;
        }

        done.Add($"Wykonano {tool.Name}");
        return new JsonObject { ["result"] = Result(outcome) };
    }

    /// <summary>The structured answer when the tool gives one, else its text, read as JSON when it is that.</summary>
    private static JsonNode? Result(ToolOutcome outcome)
    {
        if (outcome.Structured is { } structured)
        {
            return JsonSerializer.SerializeToNode(structured);
        }

        try
        {
            return outcome.Text.TrimStart() is ['{' or '[', ..] ? JsonNode.Parse(outcome.Text) : JsonValue.Create(outcome.Text);
        }
        catch (JsonException)
        {
            return JsonValue.Create(outcome.Text);
        }
    }

    /// <summary>A call on the person's own account belongs to no household, so its admins do not read it.</summary>
    private void Log(Automation automation, AutomationTool tool, string? arguments, string result, bool failed, bool own) =>
        calls.Add(ToolCall.RecordForAutomation(
            automation.EffectiveUserId, own ? null : automation.HouseholdId ?? tool.HouseholdId, automation.Id, automation.Name,
            tool.Name, arguments, result, failed, tool.ReadOnly, time));

    /// <summary>
    /// A household automation's tool is told that household (or the person's own account) under the name the tool takes,
    /// whatever the flow spelled or left out, so no other household is reached.
    /// </summary>
    internal static string? Arguments(Guid? householdId, FlowAction action, AutomationTool tool)
    {
        var arguments = action.Args is { ValueKind: JsonValueKind.Object } args
            ? args.EnumerateObject().ToDictionary(p => p.Name, p => p.Value)
            : [];
        if (householdId is { } household)
        {
            var spelled = arguments.Keys.Where(FlowAction.IsHouseholdKey).ToList();
            var names = tool.Kind == ToolSourceKind.HomeMix ? ["household"] : Declared(tool.InputSchema);
            if (names.Count == 0)
            {
                names = spelled;
            }

            var value = JsonSerializer.SerializeToElement(
                action.ArgumentHousehold() == FlowAction.MyAccount ? FlowAction.MyAccount : household.ToString());
            foreach (var name in spelled)
            {
                arguments.Remove(name);
            }

            foreach (var name in names)
            {
                arguments[name] = value;
            }
        }

        return arguments.Count == 0 ? null : JsonSerializer.Serialize(arguments);
    }

    private static List<string> Declared(JsonElement schema) =>
        schema.ValueKind == JsonValueKind.Object && schema.TryGetProperty("properties", out var properties)
        && properties.ValueKind == JsonValueKind.Object
            ? [.. properties.EnumerateObject().Select(p => p.Name).Where(FlowAction.IsHouseholdKey)]
            : [];

    private static string Reference(Automation automation) => $"automation:{automation.Id}";

    private static string? Joined(IEnumerable<string> lines)
    {
        var text = string.Join(" ", lines);
        return text.Length == 0 ? null : text;
    }
}
