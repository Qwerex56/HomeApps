namespace HomeMix.Domain.Manifests;

/// <summary><c>homemix.json</c> <c>events</c> (household-events 2.8, 2.10): what the add-on announces and what it listens to.</summary>
/// <param name="Listens">Each as <c>source:type</c>, e.g. <c>devices:device.event.button</c>.</param>
public sealed record AddonEventsDeclaration(IReadOnlyList<AddonEvent> Publishes, IReadOnlyList<string> Listens)
{
    public const int MaxPublishes = 20;
    public const int MaxListens = 20;
}
