namespace Jarvis.Domain.Events;

/// <summary>
/// household-events 2.15, 2.17: an address a connected app's session wants to be woken at. What it may receive is fixed
/// from the consent at registration; the person's role is checked again before every delivery.
/// </summary>
public sealed class EventWebhook
{
    public const int MaxUrlLength = 512;
    public const int MaxClientIdLength = 64;
    public const int MaxSecretLength = 128;
    public const int MaxEventTypes = 50;
    public const int MaxErrorLength = 500;
    public const int MaxPerApp = 5;

    /// <summary>This many deliveries in a row that failed for good switch the webhook off.</summary>
    public const int MaxFailures = 10;

    private EventWebhook() { }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public Guid SessionId { get; private set; }

    public string ClientId { get; private set; } = string.Empty;

    public string Url { get; private set; } = string.Empty;

    public string SecretHash { get; private set; } = string.Empty;

    public string EncryptedSecret { get; private set; } = string.Empty;

    public EventScope Scope { get; private set; }

    public Guid? HouseholdId { get; private set; }

    public bool AllowLocation { get; private set; }

    /// <summary>Empty: every type.</summary>
    public string[] EventTypes { get; private set; } = [];

    public bool Enabled { get; private set; }

    public int ConsecutiveFailures { get; private set; }

    public string? LastError { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static EventWebhook Register(
        Guid userId, Guid sessionId, string clientId, string url, string secretHash, string encryptedSecret, EventScope scope,
        Guid? householdId, bool allowLocation, IReadOnlyList<string> eventTypes, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(url);
        ArgumentNullException.ThrowIfNull(eventTypes);
        return new EventWebhook
        {
            Id = Guid.CreateVersion7(now),
            UserId = userId,
            SessionId = sessionId,
            ClientId = clientId,
            Url = url,
            SecretHash = secretHash,
            EncryptedSecret = encryptedSecret,
            Scope = scope,
            HouseholdId = scope == EventScope.Household ? householdId : null,
            AllowLocation = allowLocation,
            EventTypes = [.. eventTypes],
            Enabled = true,
            CreatedAt = now,
        };
    }

    /// <summary>Whether the event is one this webhook asked for; who may see it is checked separately.</summary>
    public bool Wants(string scope, Guid? householdId, Guid? userId, string type, bool isLocation) =>
        Enabled
        && scope == Scope.ToString()
        && (Scope == EventScope.Account ? userId == UserId : householdId == HouseholdId)
        && (AllowLocation || !isLocation)
        && (EventTypes.Length == 0 || EventTypes.Contains(type, StringComparer.Ordinal));

    public void Delivered()
    {
        ConsecutiveFailures = 0;
        LastError = null;
    }

    /// <summary>A delivery failed after all its retries. True when this one switched the webhook off.</summary>
    public bool DeliveryFailed(string error)
    {
        ArgumentNullException.ThrowIfNull(error);
        ConsecutiveFailures++;
        LastError = error.Length > MaxErrorLength ? error[..MaxErrorLength] : error;
        if (!Enabled || ConsecutiveFailures < MaxFailures)
        {
            return false;
        }

        Enabled = false;
        return true;
    }
}
