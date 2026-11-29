using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using HomeApps.BuildingBlocks.Testing;
using Jarvis.Application.Common;
using Jarvis.Domain.ToolCalls;

namespace Jarvis.Api.Tests;

/// <summary>Spec 2.13: "Tak, nie pytaj więcej" is remembered per person; the list is the person's own to read and change (2.14).</summary>
[Collection(nameof(JarvisCollection))]
public sealed class PreApprovedToolsTests(JarvisFactory factory) : IDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private readonly Guid _person = Guid.NewGuid();

    public void Dispose() => factory.Brain.IsReady = true;

    [Fact]
    public async Task Approving_with_remember_runs_the_tool_keeps_it_and_the_next_call_does_not_ask()
    {
        var waiting = await AskToDeleteAsync(_person, "Mleko");

        var decided = await DecideAsync(_person, waiting.Id, new { approve = true, remember = true });
        var again = await AskToDeleteAsync(_person, "Chleb", expectWaiting: false);
        var list = await ListAsync(_person);

        Assert.Equal(ToolCallStatus.Done, decided.Status);
        Assert.Equal(ToolCallStatus.Done, again.Status);
        Assert.Equal("todo_delete_task", Assert.Single(list).ToolName);
    }

    [Fact]
    public async Task Approving_without_remember_keeps_nothing_and_another_person_is_still_asked()
    {
        var waiting = await AskToDeleteAsync(_person, "Ser");
        await DecideAsync(_person, waiting.Id, new { approve = true, remember = false });
        var other = Guid.NewGuid();
        var rememberedByOther = await AskToDeleteAsync(other, "Jajka");
        await DecideAsync(other, rememberedByOther.Id, new { approve = true, remember = true });

        var stranger = await AskToDeleteAsync(_person, "Masło");

        Assert.Empty(await ListAsync(_person));
        Assert.Equal(ToolCallStatus.NeedsConfirmation, stranger.Status);
        Assert.Single(await ListAsync(other));
    }

    [Fact]
    public async Task Removing_a_tool_makes_JARVIS_ask_again()
    {
        await DecideAsync(_person, (await AskToDeleteAsync(_person, "Woda")).Id, new { approve = true, remember = true });

        var removed = await factory.CreateAuthenticatedClient(_person).DeleteAsync("/jarvis/api/preapproved-tools/todo_delete_task");
        var asked = await AskToDeleteAsync(_person, "Sok");

        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.Empty(await ListAsync(_person));
        Assert.Equal(ToolCallStatus.NeedsConfirmation, asked.Status);
    }

    [Fact]
    public async Task An_assistant_and_a_connected_app_cannot_read_or_change_the_list()
    {
        var assistant = factory.CreateAssistantClient(_person);
        var app = factory.CreateClient(TestJwt.CreateAppToken(_person, JarvisFactory.Resource, "app_claude"));

        foreach (var client in new[] { assistant, app })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/jarvis/api/preapproved-tools")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync("/jarvis/api/preapproved-tools/todo_delete_task")).StatusCode);
        }
    }

    private async Task<ActionView> AskToDeleteAsync(Guid person, string title, bool expectWaiting = true)
    {
        factory.Brain.Script = async mcp =>
            (await mcp.CallTextAsync("todo_delete_task", new Dictionary<string, object?> { ["title"] = title })).Text;
        var answer = await AssistantTests.AskAsync(factory, person, $"usuń {title}");
        var action = Assert.Single(answer.Actions);
        Assert.Equal(expectWaiting ? ToolCallStatus.NeedsConfirmation : ToolCallStatus.Done, action.Status);
        return action;
    }

    private async Task<ActionView> DecideAsync(Guid person, Guid action, object body)
    {
        var response = await factory.CreateAuthenticatedClient(person).PostAsJsonAsync($"/jarvis/api/confirmations/{action}", body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ActionView>(Json))!;
    }

    private async Task<List<PreApprovedToolView>> ListAsync(Guid person) =>
        (await factory.CreateAuthenticatedClient(person).GetFromJsonAsync<List<PreApprovedToolView>>("/jarvis/api/preapproved-tools", Json))!;
}
