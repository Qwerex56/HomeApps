namespace HomeApps.Contracts.HomeMix;

/// <summary>household-events: an add-on was uninstalled from a household (<c>Household</c>) or an account (<c>User</c>).</summary>
public sealed record AddonInstallationRemoved(
    Guid InstallationId,
    string AddonId,
    string TargetKind,
    Guid TargetId,
    DateTimeOffset RemovedAt) : IIntegrationEvent;
