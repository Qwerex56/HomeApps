using Jarvis.Domain.Events;

namespace Jarvis.Domain.Automations;

/// <summary>
/// automations 2.27: the shape (never the content) of a tool's answer, taken from one call. One per tool and household;
/// for the account scope <see cref="HouseholdId"/> holds the person, so nobody sees another's sample.
/// </summary>
public sealed class CatalogSample
{
    public const int MaxToolLength = 128;
    public const int MaxVersionLength = 64;

    private CatalogSample()
    {
    }

    public Guid Id { get; private set; }

    public EventScope Scope { get; private set; }

    public Guid? HouseholdId { get; private set; }

    public string ToolName { get; private set; } = string.Empty;

    public string SourceVersion { get; private set; } = string.Empty;

    public string OutputSchemaJson { get; private set; } = string.Empty;

    public DateTimeOffset SampledAt { get; private set; }

    public static CatalogSample Take(EventScope scope, Guid ownerId, string toolName, string? sourceVersion, string outputSchemaJson, DateTimeOffset now)
    {
        var sample = new CatalogSample { Id = Guid.CreateVersion7(), Scope = scope, HouseholdId = ownerId, ToolName = toolName };
        sample.Retake(sourceVersion, outputSchemaJson, now);
        return sample;
    }

    public void Retake(string? sourceVersion, string outputSchemaJson, DateTimeOffset now)
    {
        SourceVersion = Version(sourceVersion);
        OutputSchemaJson = outputSchemaJson;
        SampledAt = now;
    }

    /// <summary>Whether the sample still describes this version of the source.</summary>
    public bool Fits(string? sourceVersion) => SourceVersion == Version(sourceVersion);

    private static string Version(string? version) =>
        version is null ? string.Empty : version.Length <= MaxVersionLength ? version : version[..MaxVersionLength];
}
