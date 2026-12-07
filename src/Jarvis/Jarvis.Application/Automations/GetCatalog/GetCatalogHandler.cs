using FluentResults;
using HomeApps.BuildingBlocks.Application.Messaging;
using HomeApps.Contracts.Households;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Gateway;

namespace Jarvis.Application.Automations.GetCatalog;

internal sealed class GetCatalogHandler(
    AutomationAccess access, IAutomationTools tools, ITriggerSources sources, IHouseholdCeilings ceilings)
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
                    triggers.Add(new CatalogTrigger(Household, "devices", device.Name, "device.state", "Zmiana stanu", device.DeviceId, device.Fields));
                }

                triggers.AddRange(device.Events.Select(e =>
                    new CatalogTrigger(Household, "devices", device.Name, $"device.event.{e}", e, device.DeviceId, [])));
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
            .Select(a => new CatalogTrigger(scope, a.Source, a.SourceName, a.Type, a.Title, null, a.Fields)));

        var ceiling = query.HouseholdId is { } id ? await ceilings.GetAsync(id, cancellationToken) : null;
        var actions = new List<CatalogAction>();
        foreach (var tool in await tools.ListAsync(query.UserId, "automation:catalog", cancellationToken))
        {
            var addon = tool.Kind == ToolSourceKind.HomeMix;
            if ((tool.Kind == ToolSourceKind.Core && !tool.ReadOnly)
                || (query.HouseholdId is null && !addon)
                || ((tool.Kind == ToolSourceKind.Devices || tool.HouseholdId is not null) && (query.HouseholdId is null || tool.HouseholdId != query.HouseholdId))
                || (ceiling is not null && !ceiling.AllowsForAutomation(Source(tool), true)))
            {
                continue;
            }

            actions.Add(new CatalogAction(
                tool.Name, tool.Title, tool.Description, Group(tool.Kind), tool.SourceName, tool.InputSchema, tool.ReadOnly,
                tool.Destructive, addon));
        }

        return new AutomationCatalogView(triggers, actions);
    }

    private static CatalogTrigger Core(string source, string name, string type, string title) =>
        new(Household, source, name, type, title, null, []);

    private static ToolSource Source(AutomationTool tool) => new(tool.SourceName, tool.SourceName, new Uri("http://source.invalid"), tool.Kind);

    private static string Group(ToolSourceKind kind) => kind switch
    {
        ToolSourceKind.Devices => "device",
        ToolSourceKind.HomeMix => "addon",
        ToolSourceKind.Plugins => "plugin",
        _ => "core",
    };
}
