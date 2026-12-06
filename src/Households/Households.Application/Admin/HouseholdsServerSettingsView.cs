namespace Households.Application.Admin;

/// <param name="MaxBusEventDays">The limit in force.</param>
/// <param name="DefaultMaxBusEventDays">What the configuration says, used until the Owner sets a limit.</param>
public sealed record HouseholdsServerSettingsView(int MaxBusEventDays, int DefaultMaxBusEventDays);
