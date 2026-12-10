using HomeMix.Domain.Manifests;

namespace HomeMix.Application.Events;

/// <summary>One event type an installed add-on may announce, with the data it describes (household-events 2.18).</summary>
/// <param name="TargetKind"><c>Household</c> or <c>User</c>.</param>
/// <param name="TargetId">The household id, or the user id for an account.</param>
public sealed record AddonEventSchemaView(
    Guid InstallationId,
    string AddonId,
    LocalizedText AddonName,
    string TargetKind,
    Guid TargetId,
    string Type,
    LocalizedText Title,
    IReadOnlyDictionary<string, AddonEventField> Data,
    string? SourceVersion = null);
