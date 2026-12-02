using Households.Application.Common;
using Households.Domain.Households;

namespace Households.Application.Assistant;

/// <summary>
/// The household's assistant as the settings tab shows it (D2, D9). <see cref="BusEventDays"/> is already capped by
/// <see cref="MaxBusEventDays"/>, the server's limit; <see cref="TimeZone"/> is the household's effective IANA zone.
/// </summary>
public sealed record AssistantView(
    bool Enabled, string Name, AssistantAccessLevel AccessLevel, AssistantToolSources ToolSources, int EventDays, int LocationEventDays,
    int BusEventDays = HouseholdAssistant.DefaultBusEventDays,
    bool AutomationsCanChange = true,
    int MaxBusEventDays = HouseholdAssistant.MaxBusEventDays,
    string TimeZone = HouseholdTimeZones.Fallback);
