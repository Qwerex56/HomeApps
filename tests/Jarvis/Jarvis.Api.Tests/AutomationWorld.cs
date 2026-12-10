using System.Globalization;
using System.Text.Json;
using HomeApps.Contracts.Households;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Automations;
using Jarvis.Application.Automations.EvaluateEvent;
using Jarvis.Application.Automations.EvaluateGraph;
using Jarvis.Application.Automations.SaveAutomation;
using Jarvis.Application.Gateway;
using Jarvis.Domain.Automations;
using Jarvis.Domain.Events;
using Jarvis.Infrastructure.Automations;
using Jarvis.Infrastructure.Events;
using Microsoft.Extensions.Caching.Memory;

namespace Jarvis.Api.Tests;

/// <summary>A household with an admin, a Member and a thermostat, and the S5 handlers over fakes: no database, no network.</summary>
internal sealed class AutomationWorld : IDisposable
{
    public const string Thermostat = "device_therm_set";

    private readonly MemoryCache _cache = new(new MemoryCacheOptions());

    public AutomationWorld()
    {
        Roles.Set[(Home, Admin)] = HouseholdRole.Admin;
        Roles.Set[(Home, Member)] = HouseholdRole.Member;
        Ceilings.Set[Home] = new HouseholdCeiling(true, false, true, true, true) { AutomationsCanChange = true };
        Tools.Add(Thermostat, ToolSourceKind.Devices, destructive: true, household: Home);
    }

    public static DateTimeOffset Now { get; } = DateTimeOffset.Parse("2026-12-01T12:00:00Z", CultureInfo.InvariantCulture);

    public Guid Home { get; } = Guid.NewGuid();

    public Guid Admin { get; } = Guid.NewGuid();

    public Guid Member { get; } = Guid.NewGuid();

    public FakeAutomationRepository Automations { get; } = new();

    public FakeHouseholdRoles Roles { get; } = new();

    public FakeCeilings Ceilings { get; } = new();

    public FakeAutomationTools Tools { get; } = new();

    public FakeAutomationWebhooks Webhooks { get; } = new();

    public FakeToolCallRepository Calls { get; } = new();

    public FakeBus Bus { get; } = new();

    public AutomationAccess Access => new(Automations, Roles);

    public static FlowAction Set(string value = "heat") => new(FlowAction.McpTool, Thermostat, JsonElement.Parse($$"""{"control":"mode","value":"{{value}}"}"""));

    public static FlowAction Notify(params Guid[] users) => new(FlowAction.Notification, Notify: new FlowNotify(users, "t", "b"));

    public static FlowTrigger Temperature() => new("Household", "devices", "device.state");

    public static FlowCondition Cold() => new("and", [new FlowRule("temperature", "lt", JsonElement.Parse("19"))]);

    public SaveAutomationHandler Saver() => new(Automations, Access, Tools, Roles, new SsrfGuard(), Bus, Schedules(), new FixedTime(Now));

    public AutomationSchedules Schedules(TimeProvider? clock = null) => new(Automations, Ceilings, clock ?? new FixedTime(Now));

    public AutomationRunner Runner(IAutomationThrottle throttle, TimeProvider time) => new(
        Automations, Roles, Tools, new GraphExecutor(new ActionExecutor(Tools, Webhooks, Ceilings, Roles, Calls, throttle, Bus, time), time),
        Bus, Sender, Schedules(time), time);

    public Automation Add(Guid author, params FlowAction[] actions) => Add(author, Temperature(), Cold(), actions);

    public Automation Add(Guid author, FlowTrigger trigger, FlowCondition? condition, params FlowAction[] actions)
    {
        var automation = Automation.Create(EventScope.Household, Home, author, Now);
        automation.Define("Heating", trigger, condition, new FlowActions(actions, []), author, false, true, Now);
        Automations.Add(automation);
        return automation;
    }

    public AutomationSignal Signal(string data = """{"temperature":13}""", string visibility = "Member", Guid? id = null) => new(
        id ?? Guid.NewGuid(), "Household", Home, null, "devices", "device.state", "s", visibility, false, Now, JsonElement.Parse(data));

    public RecordingSender Sender { get; } = new();

    public Task RunAsync(Automation automation, AutomationSignal signal, IAutomationThrottle? throttle = null, TimeProvider? clock = null)
    {
        var time = clock ?? new FixedTime(Now);
        throttle ??= new AutomationThrottle(_cache, time);
        return new RunAutomationHandler(Automations, Ceilings, Runner(throttle, time), throttle, time)
            .Handle(new RunAutomationCommand(automation.Id, signal), CancellationToken.None);
    }

    public void Dispose() => _cache.Dispose();
}
