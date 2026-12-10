using System.Text.Json;
using Jarvis.Application.Gateway;

namespace Jarvis.Application.Abstractions;

/// <summary>A tool of the gateway as an automation may use it.</summary>
/// <param name="Name">The name at the gateway.</param>
/// <param name="Destructive">Needs a confirmation (2.24).</param>
/// <param name="HouseholdId">The household a device's tool belongs to.</param>
/// <param name="OnComputer">A tool on a person's own computer, which a satellite never reaches.</param>
public sealed record AutomationTool(
    string Name, string Title, string? Description, JsonElement InputSchema, bool ReadOnly, bool Destructive,
    string SourceName, ToolSourceKind Kind, Guid? HouseholdId, bool OnComputer = false,
    JsonElement? OutputSchema = null, string? SourceVersion = null);
