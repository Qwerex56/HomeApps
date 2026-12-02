using System.Text.Json;

namespace Jarvis.Domain.Events;

/// <summary>
/// household-events 2.1, 2.4: one fact on the bus, kept for catching up. It names a change and does not carry the full
/// data. Text from a source is cut and cleaned here, so a receiver can show it as it is.
/// </summary>
public sealed class BusEvent
{
    public const int MaxSourceLength = 64;
    public const int MaxTypeLength = 128;
    public const int MaxSummaryLength = 256;
    public const int MaxDataLength = 8192;

    /// <summary>The longest a household may keep its history; the household's own setting shortens it.</summary>
    public static readonly TimeSpan HouseholdLifetime = TimeSpan.FromDays(30);

    public static readonly TimeSpan AccountLifetime = TimeSpan.FromDays(7);

    private BusEvent() { }

    public Guid Id { get; private set; }

    public EventScope Scope { get; private set; }

    /// <summary>Set for a household event only.</summary>
    public Guid? HouseholdId { get; private set; }

    /// <summary>
    /// Whose account an account event is. On a household event the person it is about, kept so "forget me" finds it;
    /// it gives that person no right to see it, so account queries must also filter by <see cref="Scope"/>.
    /// </summary>
    public Guid? UserId { get; private set; }

    public string Source { get; private set; } = string.Empty;

    public string Type { get; private set; } = string.Empty;

    public string Summary { get; private set; } = string.Empty;

    public EventVisibility Visibility { get; private set; }

    public bool IsLocation { get; private set; }

    public string? DataJson { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    /// <summary>The broker's message id, when the event is deduplicated by it; unique per <see cref="Source"/>.</summary>
    public Guid? SourceMessageId { get; private set; }

    public static BusEvent Record(
        EventScope scope, Guid? householdId, Guid? userId, string source, string type, string summary,
        EventVisibility visibility, bool isLocation, string? dataJson, DateTimeOffset occurredAt, DateTimeOffset now,
        Guid? sourceMessageId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(type);
        if (scope == EventScope.Household ? householdId is null : userId is null)
        {
            throw new ArgumentException("A household event needs a household, an account event a user.", nameof(scope));
        }

        // A source's clock may run ahead; the database takes UTC only.
        var at = (occurredAt > now ? now : occurredAt).ToUniversalTime();
        return new BusEvent
        {
            Id = Guid.CreateVersion7(now),
            Scope = scope,
            HouseholdId = scope == EventScope.Household ? householdId : null,
            UserId = userId,
            Source = Clean(source, MaxSourceLength),
            Type = Clean(type, MaxTypeLength),
            Summary = Clean(summary, MaxSummaryLength),
            Visibility = visibility,
            IsLocation = isLocation,
            DataJson = Usable(dataJson),
            OccurredAt = at,
            SourceMessageId = sourceMessageId,
            ExpiresAt = at + (scope == EventScope.Household ? HouseholdLifetime : AccountLifetime),
        };
    }

    private static string Clean(string? text, int max)
    {
        var clean = new string([.. (text ?? string.Empty).Select(c => char.IsControl(c) ? ' ' : c)]).Trim();
        if (clean.Length <= max)
        {
            return clean;
        }

        // Never half of a surrogate pair: the database refuses it.
        return clean[..(char.IsHighSurrogate(clean[max - 1]) ? max - 1 : max)];
    }

    /// <summary>Data that is not JSON, is too long or holds a NUL (which <c>jsonb</c> refuses) is left out; the event stays.</summary>
    private static string? Usable(string? json)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > MaxDataLength || json.Contains("\\u0000", StringComparison.Ordinal))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            return json;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
