using HomeApps.Contracts.Households;

namespace HomeApps.Plugins.Manifest;

/// <summary>
/// The manifest as clients read it at <c>GET /plugins/{id}/manifest</c>: the web app, the hub and JARVIS. Every path is
/// absolute on the HomeApps host. Change it only by adding optional fields; anything else needs a new
/// <see cref="ManifestVersion"/>, which older web apps skip.
/// </summary>
public sealed record PluginManifestDocument(
    int ManifestVersion,
    string Id,
    string Version,
    PluginRequirementsDocument Requires,
    LocalizedText Name,
    LocalizedText? Description,
    string Icon,
    IReadOnlyList<DataScope> Scopes,
    PluginEnablementDocument? Enablement,
    IReadOnlyList<PluginPermission> Permissions,
    PluginEndpointsDocument Endpoints,
    PluginUiDocument? Ui,
    IReadOnlyList<DisplayScreen> Display,
    PluginMcp? Mcp,
    PluginEventsDocument Events,
    IReadOnlyList<PluginNotificationCategory> Notifications)
{
    public const int CurrentVersion = 1;

    public static PluginManifestDocument From(PluginManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        var basePath = manifest.BasePath;
        var api = $"{basePath}/api/v1";

        return new PluginManifestDocument(
            CurrentVersion,
            manifest.Id,
            manifest.Version,
            new PluginRequirementsDocument(manifest.MinHomeAppsVersion),
            manifest.Name,
            manifest.Description,
            manifest.Icon,
            manifest.Scopes,
            manifest.Enablement is null ? null : new PluginEnablementDocument(DataScope.Household, manifest.Enablement.MinRole, $"{api}/households/{{householdId}}/enablement"),
            manifest.Permissions,
            new PluginEndpointsDocument(
                api,
                $"{basePath}/openapi/v1.json",
                manifest.Mcp is null ? null : $"{basePath}/mcp",
                $"{basePath}/health/ready",
                manifest.Realtime is null ? null : $"{basePath}/{manifest.Realtime}"),
            manifest.Ui is null
                ? null
                : new PluginUiDocument($"{basePath}/ui/entry.js", $"{basePath}/ui/entry.css", manifest.Ui.Routes, manifest.Ui.Widgets, manifest.Ui.Settings),
            manifest.Display.Select(d => d with { Path = $"{api}/{d.Path}" }).ToList(),
            manifest.Mcp,
            new PluginEventsDocument(
                manifest.Events.Publishes.Select(t => t.FullName!).ToList(),
                manifest.Events.Consumes.Select(t => t.FullName!).ToList(),
                manifest.Events.Schemas.Count == 0
                    ? null
                    : manifest.Events.Schemas.Select(s => new PluginEventSchemaDocument(s.Message.FullName!, s.Title, s.Data)).ToList()),
            manifest.Notifications);
    }
}

/// <param name="HomeApps">The oldest HomeApps version the plugin works with.</param>
public sealed record PluginRequirementsDocument(string HomeApps);

/// <param name="Path">GET for any member: is it on here; PUT <c>{ "enabled": true }</c> for <see cref="MinRole"/> and up.</param>
public sealed record PluginEnablementDocument(DataScope Scope, HouseholdRole MinRole, string Path);

/// <param name="Mcp"><c>null</c> when the plugin has no MCP server.</param>
/// <param name="Realtime">The realtime hub; <c>null</c> without one. Added in HomeApps 2.2.0.</param>
public sealed record PluginEndpointsDocument(string Api, string OpenApi, string? Mcp, string Health, string? Realtime = null);

/// <param name="Entry">The ES module the web app imports (docs/plugins.md, "UI").</param>
/// <param name="Style">Its stylesheet, when the build produced one.</param>
public sealed record PluginUiDocument(
    string Entry,
    string Style,
    IReadOnlyList<PluginRoute> Routes,
    IReadOnlyList<PluginWidget> Widgets,
    bool Settings);

/// <summary>Full .NET type names of the messages (e.g. <c>HomeApps.Contracts.Households.MemberLeft</c>).</summary>
public sealed record PluginEventsDocument(
    IReadOnlyList<string> Publishes, IReadOnlyList<string> Consumes, IReadOnlyList<PluginEventSchemaDocument>? Schemas = null);
