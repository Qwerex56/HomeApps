using HomeMix.Domain.Installations;
using HomeMix.Domain.Manifests;

namespace HomeMix.Application.Triggers;

/// <summary>One trigger of one installation to run, for a device's occurrence or for an event of the bus (exactly one is set).</summary>
public sealed record TriggerRun(
    Installation Installation, AddonManifest Manifest, AddonTrigger Trigger, TriggerOccurrence? Occurrence, BusEventTriggerOccurrence? BusEvent = null);
