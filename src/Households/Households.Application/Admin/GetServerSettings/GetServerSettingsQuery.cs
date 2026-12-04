using HomeApps.BuildingBlocks.Application.Messaging;

namespace Households.Application.Admin.GetServerSettings;

/// <summary>household-events Q1: the server-wide household settings, for server admins (the Api authorizes).</summary>
public sealed record GetServerSettingsQuery : IQuery<HouseholdsServerSettingsView>;
