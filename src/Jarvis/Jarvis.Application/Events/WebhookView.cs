using System.Text.Json.Serialization;
using Jarvis.Domain.Events;

namespace Jarvis.Application.Events;

/// <summary>A webhook as its owner reads it. <see cref="Secret"/> is answered once, when the server made it.</summary>
public sealed record WebhookView(
    Guid Id, string Url, string Scope, Guid? HouseholdId, IReadOnlyList<string> EventTypes, bool AllowLocation, bool Enabled,
    int ConsecutiveFailures, string? LastError, DateTimeOffset CreatedAt,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Secret = null)
{
    public static WebhookView Of(EventWebhook w, string? secret = null)
    {
        ArgumentNullException.ThrowIfNull(w);
        return new WebhookView(
            w.Id, w.Url, w.Scope.ToString(), w.HouseholdId, w.EventTypes, w.AllowLocation, w.Enabled, w.ConsecutiveFailures,
            w.LastError, w.CreatedAt, secret);
    }
}
