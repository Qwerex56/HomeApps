using HomeMix.Domain.Installations;
using HomeMix.Domain.Tools;

namespace HomeMix.Domain.Manifests;

/// <summary>
/// An add-on's <c>homemix.json</c> after <see cref="AddonManifestParser"/> checked it (docs/homemix.md). The original
/// JSON is kept next to it in the package, so fields added by later stages (tools) are never lost.
/// </summary>
public sealed record AddonManifest(
    string Id,
    string Version,
    string RequiresHomeApps,
    LocalizedText Name,
    LocalizedText? Description,
    string Icon,
    IReadOnlyList<TargetKind> Targets,
    string Entry,
    IReadOnlyList<AddonPage> Pages,
    IReadOnlyList<AddonWidget> Widgets,
    IReadOnlyList<string> Capabilities,
    IReadOnlyList<string> Network,
    IReadOnlyList<AddonPermission> Permissions,
    bool Jarvis,
    IReadOnlyList<AddonTool> Tools,
    AddonSummary? Summary,
    IReadOnlyList<AddonTrigger> Triggers,
    AddonEventsDeclaration? Events = null)
{
    /// <summary>The types the add-on announces; empty without <c>events</c>.</summary>
    public IReadOnlyList<string> PublishedEvents() => Events?.Publishes.Select(e => e.Type).ToList() ?? [];

    /// <summary>What the add-on listens to, as <c>source:type</c>; empty without <c>events</c>.</summary>
    public IReadOnlyList<string> ListenedEvents() => Events?.Listens ?? [];
}
