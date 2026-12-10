using System.Text.Json;
using FluentResults;
using HomeApps.BuildingBlocks.Application.Messaging;
using HomeApps.Contracts.Households;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Gateway;
using Jarvis.Domain.Automations;
using Jarvis.Domain.Events;

namespace Jarvis.Application.Automations.GetCatalog;

internal sealed class GetCatalogHandler(
    AutomationAccess access, IAutomationTools tools, ITriggerSources sources, IHouseholdCeilings ceilings,
    ICatalogSampleRepository samples, IAutomationRepository automations)
    : IQueryHandler<GetCatalogQuery, AutomationCatalogView>
{
    private const string Household = "Household";
    private const string Account = "Account";

    public async Task<Result<AutomationCatalogView>> Handle(GetCatalogQuery query, CancellationToken cancellationToken)
    {
        HouseholdRole? role = null;
        if (query.HouseholdId is { } asked)
        {
            var member = await access.MemberAsync(asked, query.UserId, cancellationToken);
            if (member.IsFailed)
            {
                return member.ToResult();
            }

            role = member.Value;
        }

        var triggers = new List<CatalogTrigger>();
        if (query.HouseholdId is { } household)
        {
            foreach (var device in await sources.DevicesAsync(household, query.UserId, cancellationToken))
            {
                if (device.Fields.Count > 0)
                {
                    triggers.Add(new CatalogTrigger(Household, "devices", device.Name, "device.state", "Zmiana stanu", device.DeviceId, device.Fields, device.SourceVersion));
                }

                triggers.AddRange(device.Events.Select(e =>
                    new CatalogTrigger(Household, "devices", device.Name, $"device.event.{e}", e, device.DeviceId, [], device.SourceVersion)));
            }

            triggers.Add(Core("devices", "Urządzenia", "device.went_silent", "Urządzenie przestało się odzywać"));
            triggers.Add(Core("households", "Dom", "member.joined", "Ktoś dołączył do domu"));
            triggers.Add(Core("households", "Dom", "member.left", "Ktoś opuścił dom"));
            triggers.Add(Core("households", "Dom", "household.updated", "Zmieniono dane domu"));
            triggers.Add(Core("households", "Dom", "household.ownership_transferred", "Dom ma nowego właściciela"));
            if (role >= HouseholdRole.Admin)
            {
                triggers.Add(Core("households", "Dom", "member.role_changed", "Zmieniono rolę domownika"));
                triggers.Add(Core("households", "Dom", "invite.created", "Utworzono zaproszenie"));
                triggers.Add(Core("devices", "Urządzenia", "device.paired", "Sparowano urządzenie"));
                triggers.Add(Core("homemix", "Dodatki", "addon.removed", "Odinstalowano dodatek"));
            }
        }
        else
        {
            triggers.Add(new CatalogTrigger(Account, "accounts", "Konto", "account.profile_updated", "Zmieniono profil", null, []));
            triggers.Add(new CatalogTrigger(Account, "accounts", "Konto", "account.signed_in", "Zalogowano się", null,
                [new EventField("method", "Sposób", "string"), new EventField("clientApp", "Aplikacja", "string")]));
            triggers.Add(new CatalogTrigger(Account, "homemix", "Dodatki", "addon.removed", "Odinstalowano dodatek", null,
                [new EventField("addonId", "Dodatek", "string")]));
            triggers.Add(new CatalogTrigger(Account, "notifications", "Powiadomienia", "notification.requested", "Nowe powiadomienie", null,
                [new EventField("source", "Źródło", "string"), new EventField("category", "Rodzaj", "string")]));
        }

        // 2.38: the end of a run is an event too, in the scope of the automation that ran.
        IReadOnlyList<EventField> runFields =
        [
            new EventField("automationId", "Automatyzacja", "string"), new EventField("name", "Nazwa", "string"),
            new EventField("status", "Wynik", "string"), new EventField("partial", "Częściowo", "boolean"),
        ];
        var own = query.HouseholdId is null ? Account : Household;
        triggers.Add(new CatalogTrigger(own, AutomationNotices.RunSource, "Automatyzacje", AutomationNotices.RunCompleted, "Automatyzacja zakończyła się", null, runFields));
        triggers.Add(new CatalogTrigger(own, AutomationNotices.RunSource, "Automatyzacje", AutomationNotices.RunFailed, "Automatyzacja nie powiodła się", null, runFields));

        var scope = query.HouseholdId is null ? Account : Household;
        var addons = await sources.AddonsAsync(query.HouseholdId, query.HouseholdId is null ? query.UserId : null, cancellationToken);
        triggers.AddRange(addons
            .Where(a => a.TargetKind == (scope == Household ? Household : "User"))
            .Select(a => new CatalogTrigger(scope, a.Source, a.SourceName, a.Type, a.Title, null, a.Fields, a.SourceVersion)));

        var ceiling = query.HouseholdId is { } id ? await ceilings.GetAsync(id, cancellationToken) : null;
        var taken = (await samples.ListAsync(
            query.HouseholdId is null ? EventScope.Account : EventScope.Household, query.HouseholdId ?? query.UserId, cancellationToken))
            .ToDictionary(s => s.ToolName, StringComparer.Ordinal);
        var actions = new List<CatalogAction>();
        foreach (var tool in await tools.ListAsync(query.UserId, "automation:catalog", cancellationToken))
        {
            if (!CatalogToolFilter.InScope(tool, query.HouseholdId) || !CatalogToolFilter.Allowed(tool, ceiling))
            {
                continue;
            }

            var sample = taken.GetValueOrDefault(tool.Name) is { } found && found.Fits(tool.SourceVersion)
                ? JsonElement.Parse(found.OutputSchemaJson)
                : (JsonElement?)null;
            actions.Add(new CatalogAction(
                tool.Name, tool.Title, tool.Description, Group(tool.Kind), tool.SourceName, tool.InputSchema, tool.ReadOnly,
                tool.Destructive, tool.Kind == ToolSourceKind.HomeMix,
                tool.OutputSchema, tool.SourceVersion, sample));
        }

        return new AutomationCatalogView(
            triggers, actions,
            string.Equals(query.Kind, nameof(AutomationKind.Scene), StringComparison.OrdinalIgnoreCase)
                ? await CallableAsync(query, role, cancellationToken)
                : null);
    }

    private async Task<IReadOnlyList<CallableAutomation>> CallableAsync(
        GetCatalogQuery query, HouseholdRole? role, CancellationToken cancellationToken)
    {
        var found = query.HouseholdId is { } household
            ? await automations.ListForHouseholdAsync(household, cancellationToken)
            : await automations.ListForAccountAsync(query.UserId, cancellationToken);
        return
        [
            .. found.Where(a => a.Kind == AutomationKind.Automation && a.Graph.Manual is not null
                    && AutomationPermissions.IsListed(a, query.UserId, role) && (!a.AuthorOnlyRun || a.AuthorUserId == query.UserId))
                .Select(a => new CallableAutomation(
                    a.Id, a.Name, a.Graph.Manual!.Inputs ?? [],
                    [.. a.Graph.Nodes.Where(n => n.Type == GraphNode.Output && n.Config is not null)
                        .SelectMany(n => n.Config!.Value.Deserialize<OutputConfig>(FlowDefinition.Json)!.Values.Keys).Distinct()])),
        ];
    }

    private static CatalogTrigger Core(string source, string name, string type, string title) =>
        new(Household, source, name, type, title, null, []);

    private static string Group(ToolSourceKind kind) => kind switch
    {
        ToolSourceKind.Devices => "device",
        ToolSourceKind.HomeMix => "addon",
        ToolSourceKind.Plugins => "plugin",
        _ => "core",
    };
}
