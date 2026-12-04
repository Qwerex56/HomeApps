namespace HomeApps.Contracts.HomeMix;

/// <summary>household-events 2.8: an add-on announced an event it declared and was granted; JARVIS records it on the bus.</summary>
/// <param name="TargetKind"><c>Household</c> or <c>User</c>: the installation's, never chosen by the add-on.</param>
/// <param name="ActorUserId">Who acted: the person, or the installer for a trigger.</param>
/// <param name="CorrelationDepth">How many automations or triggers in a row led to it; <c>0</c> for a person's own action.</param>
public sealed record AddonEventPublished(
    Guid InstallationId,
    string AddonId,
    string TargetKind,
    Guid TargetId,
    Guid ActorUserId,
    string Type,
    string Summary,
    string? DataJson,
    DateTimeOffset OccurredAt,
    int CorrelationDepth = 0) : IIntegrationEvent;
