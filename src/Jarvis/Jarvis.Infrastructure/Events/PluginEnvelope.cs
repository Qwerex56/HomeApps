using System.Text.Json;

namespace Jarvis.Infrastructure.Events;

/// <summary>MassTransit's envelope read as raw JSON, since JARVIS does not reference the plugins' message types.</summary>
public sealed class PluginEnvelope
{
    public Guid? MessageId { get; set; }

    public JsonElement Message { get; set; }

    public DateTimeOffset? SentTime { get; set; }
}
