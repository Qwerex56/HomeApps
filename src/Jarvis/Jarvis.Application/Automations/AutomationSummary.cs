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
    private const string More = "… (całość w panelu Automatyzacje)";

    public static string Of(Automation automation)
    {
        var graph = automation.Graph;
        var trigger = automation.Trigger;
        var text = $"gdy {trigger.Source}: {trigger.EventType}{(trigger.Field is null ? null : $" ({trigger.Field})")}";
        if (trigger.TimeWindow is { } window)
        {
            text += $" w godz. {window.From}–{window.To}";
        }

        foreach (var (_, condition) in graph.Conditions())
        {
            var rules = condition.Rules.Select(r => $"{r.Field} {r.Cmp} {r.Value.GetRawText()}");
            text += $", jeśli {string.Join(condition.Op == "or" ? " LUB " : " I ", rules)}";
        }

        var flow = graph.Actions();
        text += $" → {string.Join("; ", flow.Then.Select(Describe))}";
        if (flow.Else.Count > 0)
        {
            text += $"; w przeciwnym razie: {string.Join("; ", flow.Else.Select(Describe))}";
        }

        text = new string([.. text.Where(c => !char.IsControl(c))]);
        return text.Length <= MaxLength ? text : text[..(MaxLength - More.Length)] + More;
    }

    private static string Describe(FlowAction action) => action.Kind switch
    {
        FlowAction.Notification => $"powiadomienie „{action.Notify!.Title}” (osób: {action.Notify.UserIds.Count})",
        FlowAction.WebhookCall => $"webhook do {(Uri.TryCreate(action.Webhook!.Url, UriKind.Absolute, out var url) ? url.Host : "?")}",
        _ => $"{action.Tool}{Arguments(action)}",
    };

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
