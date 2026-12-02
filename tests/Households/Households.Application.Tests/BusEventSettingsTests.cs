using Households.Application.Admin.GetServerSettings;
using Households.Application.Admin.UpdateServerSettings;
using Households.Application.Assistant.GetAssistant;
using Households.Application.Assistant.GetHouseholdAssistant;
using Households.Application.Assistant.UpdateAssistant;
using Households.Domain.Households;

namespace Households.Application.Tests;

/// <summary>household-events 2.4, 2.25, Q1: bus history days, the automations switch and the server's limit.</summary>
public sealed class BusEventSettingsTests
{
    private static UpdateAssistantCommand Update(Guid id, int? days = null, bool? canChange = null) =>
        new(id, true, "JARVIS", AssistantAccessLevel.ReadOnly, AssistantToolSources.All, 30, 7, days, canChange);

    [Fact]
    public async Task Defaults_are_seven_days_and_automations_may_change()
    {
        using var w = new World();
        var f = await w.Family();

        var view = (await w.Send(new GetAssistantQuery(f.Id))).Value;

        Assert.Equal((7, true, 30), (view.BusEventDays, view.AutomationsCanChange, view.MaxBusEventDays));
        Assert.False(string.IsNullOrEmpty(view.TimeZone));
    }

    [Fact]
    public async Task The_server_limit_caps_new_values_and_what_is_read()
    {
        using var w = new World();
        var f = await w.Family();
        Assert.True((await w.Send(Update(f.Id, 20, false))).IsSuccess);

        Assert.True((await w.Send(new UpdateServerSettingsCommand(14))).IsSuccess);

        Assert.Equal("household.assistant_retention_invalid", (await w.Send(Update(f.Id, 15))).Code());
        var internalView = (await w.Send(new GetHouseholdAssistantQuery(f.Id))).Value;
        Assert.Equal((14, false, 14), (internalView.BusEventDays, internalView.AutomationsCanChange, internalView.MaxBusEventDays));
        Assert.True((await w.Send(Update(f.Id))).IsSuccess);
        Assert.Equal(20, w.Household(f.Id).Assistant.BusEventDays);
        Assert.Equal(new(14, 30), (await w.Send(new GetServerSettingsQuery())).Value);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(31)]
    public async Task A_server_limit_outside_1_to_30_is_refused(int days)
    {
        using var w = new World();
        await w.Family();

        Assert.Equal("household.max_bus_event_days_invalid", (await w.Send(new UpdateServerSettingsCommand(days))).Code());
    }
}
