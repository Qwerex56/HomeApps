using System.Text.Json;
using Devices.Application.Common;
using Devices.Application.Tools;
using Devices.Application.Tests.Fakes;
using Devices.Domain.Devices;

namespace Devices.Application.Tests;

/// <summary>Generated tools declare what their answer looks like (<c>outputSchema</c>) and the descriptor version it holds for.</summary>
public sealed class GeneratedToolsOutputTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    private static ReachableDevice Reach(Device device) => ReachableDevices.Name([device]).Single();

    [Fact]
    public void State_declares_its_own_values_by_their_descriptor_types()
    {
        var tool = GeneratedTools.For(Reach(PairedDevice.Create(Now)), online: true).Single(t => t.Name == "fotel_state");

        using var output = JsonDocument.Parse(tool.OutputSchema!);
        var values = output.RootElement.GetProperty("properties").GetProperty("values").GetProperty("properties");
        Assert.Equal("integer", values.GetProperty("heating").GetProperty("type").GetString());
        Assert.Equal("boolean", output.RootElement.GetProperty("properties").GetProperty("online").GetProperty("type").GetString());
        Assert.Equal("1.0.0", tool.SourceVersion);
    }

    [Fact]
    public void Events_declare_a_list_of_events_and_set_declares_no_output()
    {
        var tools = GeneratedTools.For(Reach(PairedDevice.Create(Now)), online: true).ToDictionary(t => t.Name);

        using var events = JsonDocument.Parse(tools["fotel_events"].OutputSchema!);
        Assert.Equal("array", events.RootElement.GetProperty("properties").GetProperty("items").GetProperty("type").GetString());
        Assert.Null(tools["fotel_set"].OutputSchema);
        Assert.Equal("1.0.0", tools["fotel_set"].SourceVersion);
    }
}
