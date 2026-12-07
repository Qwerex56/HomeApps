namespace Jarvis.Application.Abstractions;

/// <summary>Whose model a link of the chain is; the names are what <c>AssistantRun.ModelSource</c> stores.</summary>
public enum ScopeKind
{
    Server,
    Household,
    Account,
    HouseholdDesktop,
    AccountDesktop,
}
