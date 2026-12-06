using HomeApps.BuildingBlocks.Application.Messaging;

namespace Households.Application.Admin.UpdateServerSettings;

/// <summary>household-events Q1: the server Owner sets the longest household bus history, 1-30 days (the Api authorizes).</summary>
public sealed record UpdateServerSettingsCommand(int MaxBusEventDays) : ICommand<HouseholdsServerSettingsView>;
