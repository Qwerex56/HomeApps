using FluentResults;
using Households.Domain.Households;

namespace Households.Domain.Settings;

/// <summary>
/// household-events Q1: what the server Owner sets for all households; one row (<see cref="DefaultKey"/>). Without it the
/// configuration (<c>Households:MaxBusEventDays</c>) applies.
/// </summary>
public sealed class HouseholdsServerSettings
{
    public const string DefaultKey = "default";
    public const int MaxKeyLength = 32;

    private HouseholdsServerSettings() { }

    public string Key { get; private set; } = DefaultKey;

    /// <summary>The longest bus history a household may keep, in days.</summary>
    public int? MaxBusEventDays { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? UpdatedByUserId { get; private set; }

    public static HouseholdsServerSettings Create() => new();

    /// <summary>The limit in force: the stored one, else the configured one, always within the allowed range.</summary>
    public static int EffectiveMaxBusEventDays(HouseholdsServerSettings? stored, int configured) =>
        Math.Clamp(stored?.MaxBusEventDays ?? configured, 1, HouseholdAssistant.MaxBusEventDays);

    public Result SetMaxBusEventDays(int days, Guid by, DateTimeOffset now)
    {
        if (days is < 1 or > HouseholdAssistant.MaxBusEventDays)
        {
            return Result.Fail(HouseholdErrors.MaxBusEventDaysInvalid);
        }

        MaxBusEventDays = days;
        UpdatedByUserId = by;
        UpdatedAt = now;
        return Result.Ok();
    }
}
