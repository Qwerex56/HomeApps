namespace Jarvis.Application.Automations;

public sealed record AutomationCatalogView(IReadOnlyList<CatalogTrigger> Triggers, IReadOnlyList<CatalogAction> Actions,
    IReadOnlyList<CallableAutomation>? CallableAutomations = null);
