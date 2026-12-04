namespace Jarvis.Application.Gateway;

/// <summary>
/// What the household's JARVIS allows in that household (H-2, D1), as a ceiling for the satellite and for any person's
/// JARVIS acting there: a disabled assistant leaves only the core sources, <see cref="ReadOnly"/> allows no change.
/// </summary>
public sealed record HouseholdCeiling(bool Enabled, bool ReadOnly, bool Plugins, bool HomeMix, bool Devices, bool SettingsUnavailable = false)
{
    public const int DefaultBusEventDays = 7;

    /// <summary>How long the household keeps its bus history (household-events 2.4); <c>null</c> when Households did not say.</summary>
    public int? BusEventDays { get; init; }

    /// <summary>household-events 2.25: whether the household's automations may change anything.</summary>
    public bool AutomationsCanChange { get; init; }

    /// <summary>The household's IANA time zone, for the hours of its automations.</summary>
    public string? TimeZone { get; init; }

    /// <summary>
    /// household-events 2.23, 2.25: an automation keeps to the tool sources the household allows, whether or not its
    /// JARVIS is switched on, and changes only with the household's automation switch.
    /// </summary>
    public bool AllowsForAutomation(ToolSource source, bool readOnly)
    {
        ArgumentNullException.ThrowIfNull(source);
        return (readOnly || AutomationsCanChange) && source.Kind switch
        {
            ToolSourceKind.Plugins => Plugins,
            ToolSourceKind.HomeMix => HomeMix,
            ToolSourceKind.Devices => Devices,
            _ => true,
        };
    }

    /// <summary>When Households cannot say: nothing but the core sources, nothing changed.</summary>
    public static HouseholdCeiling Closed { get; } = new(false, true, false, false, false);

    /// <summary>Households did not answer: the same restrictions as <see cref="Closed"/>, but the satellite says "unavailable", not "off".</summary>
    public static HouseholdCeiling Unavailable { get; } = new(false, true, false, false, false, true);

    /// <summary>From Households' <c>assistant</c> view: <c>accessLevel</c> and the flags <c>toolSources</c> as names ("Plugins, HomeMix", or "All").</summary>
    public static HouseholdCeiling From(bool enabled, string? accessLevel, string? toolSources) => new(
        enabled,
        !string.Equals(accessLevel, "Member", StringComparison.OrdinalIgnoreCase),
        Has(toolSources, "Plugins"),
        Has(toolSources, "HomeMix"),
        Has(toolSources, "Devices"));

    public bool Allows(ToolSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return source.Kind switch
        {
            ToolSourceKind.Plugins => Enabled && Plugins,
            ToolSourceKind.HomeMix => Enabled && HomeMix,
            ToolSourceKind.Devices => Enabled && Devices,
            _ => true,
        };
    }

    private static bool Has(string? flags, string name) =>
        flags is not null
        && flags.Split(',', StringSplitOptions.TrimEntries).Any(f => string.Equals(f, name, StringComparison.OrdinalIgnoreCase) || string.Equals(f, "All", StringComparison.OrdinalIgnoreCase));
}
