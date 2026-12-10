using System.Text.Json;
using Jarvis.Domain.Automations;

namespace Jarvis.Application.Automations;

/// <summary>
/// household-events 2.27: what an admin is asked to approve, in a few words. It is read in the household's chat, guests
/// included, so a webhook is named by its host only. A chat offers no buttons on one that ends with <c>More</c>.
/// </summary>
internal static class AutomationSummary
{
    /// <summary>Leaves room for the names around it in a chat message of 4000 characters.</summary>
    public const int MaxLength = 3600;
    private const int MaxPromptShown = 300;
    private const string More = "… (całość w panelu Automatyzacje)";

    public static string Of(Automation automation, IReadOnlyDictionary<Guid, string>? called = null)
    {
        var graph = automation.Graph;
        var text = string.Join(" LUB ", graph.TriggerNodes()
            .Select(t => When(automation, new AutomationGraph(graph.Version, [t], []))));

        foreach (var (_, condition) in graph.Conditions())
        {
            var rules = condition.Rules.Select(r => $"{r.Field} {r.Cmp} {r.Value.GetRawText()}");
            text += $", jeśli {string.Join(condition.Op == "or" ? " LUB " : " I ", rules)}";
        }

        var flow = graph.Actions();
        if (automation.Kind == AutomationKind.Scene)
        {
            // The called automations by their own names: a block's label is whatever the author typed.
            var names = graph.Levels().SelectMany(l => l).Where(n => n.Type == GraphNode.AutomationCall)
                .Select(n => n.Config!.Value.Deserialize<AutomationCallConfig>(FlowDefinition.Json)!)
                .Select(c => $"„{called?.GetValueOrDefault(c.AutomationId) ?? "?"}”{(c.Inputs is { ValueKind: JsonValueKind.Object } i ? $" ({i.GetRawText()})" : null)}");
            text += $" → uruchom: {string.Join("; ", names)}";
        }
        else
        {
            text += $" → {string.Join("; ", flow.Then.Select(Describe))}";
        }

        if (flow.Else.Count > 0)
        {
            text += $"; w przeciwnym razie: {string.Join("; ", flow.Else.Select(Describe))}";
        }

        var outputs = graph.Nodes.Where(n => n.Type == GraphNode.Output && n.Config is not null)
            .SelectMany(n => n.Config!.Value.Deserialize<OutputConfig>(FlowDefinition.Json)!.Values)
            .Select(v => $"{v.Key}={v.Value}").ToList();
        if (outputs.Count > 0)
        {
            text += $"; wynik dla uruchamiającego: {string.Join(", ", outputs)}";
        }

        text = new string([.. text.Where(c => !char.IsControl(c))]);
        return text.Length <= MaxLength ? text : text[..(MaxLength - More.Length)] + More;
    }

    private static string When(Automation automation, AutomationGraph graph)
    {
        if (graph.Manual is not null)
        {
            var who = automation.AllowGuests ? "domownicy i goście" : automation.AllowMembersToRun ? "domownicy" : "tylko admini";
            return $"ręcznie (uruchamiają: {who})";
        }

        if (graph.Schedule is { } schedule)
        {
            return schedule.Mode switch
            {
                ScheduleConfig.Interval => $"co {schedule.EveryMinutes} min",
                ScheduleConfig.Weekly => $"w dni {string.Join(", ", schedule.Days!)} o {schedule.Time}",
                _ => $"codziennie o {schedule.Time}",
            };
        }

        var trigger = graph.Trigger!;
        var window = trigger.TimeWindow is { } hours ? $" w godz. {hours.From}–{hours.To}" : null;
        return $"gdy {trigger.Source}: {trigger.EventType}{(trigger.Field is null ? null : $" ({trigger.Field})")}{window}";
    }

    private static string Describe(FlowAction action) => action.Kind switch
    {
        FlowAction.Notification => $"powiadomienie „{action.Notify!.Title}” (osób: {action.Notify.UserIds.Count})",
        FlowAction.WebhookCall => $"webhook do {(Uri.TryCreate(action.Webhook!.Url, UriKind.Absolute, out var url) ? url.Host : "?")}",
        FlowAction.AskJarvis => Jarvis(action.Jarvis!),
        _ => $"{action.Tool}{Arguments(action)}",
    };

    private static string Jarvis(FlowJarvis jarvis)
    {
        var prompt = jarvis.Prompt.Length <= MaxPromptShown ? jarvis.Prompt : jarvis.Prompt[..MaxPromptShown] + "…";
        var may = jarvis.Tools.Count == 0 ? "tylko czyta" : $"może zmieniać: {string.Join(", ", jarvis.Tools)}";
        return $"zapytaj Jarvisa „{prompt}” ({may})";
    }

    private static string? Arguments(FlowAction action)
    {
        if (action.Args is not { ValueKind: JsonValueKind.Object } args)
        {
            return null;
        }

        var shown = args.EnumerateObject().Where(p => !FlowAction.IsHouseholdKey(p.Name))
            .Select(p => $"{p.Name}={(p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() : p.Value.GetRawText())}")
            .ToList();
        return shown.Count == 0 ? null : $" ({string.Join(", ", shown)})";
    }
}
