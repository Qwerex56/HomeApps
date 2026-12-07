namespace Jarvis.Domain.Automations;

/// <summary>A scene is a manual automation that composes others (AU-6); until then every row is an automation.</summary>
public enum AutomationKind
{
    Automation,
    Scene,
}
