using System.Text.Json;
using FluentResults;
using HomeApps.Contracts.Households;
using HomeMix.Api.Mcp;
using HomeMix.Application.Events.PublishAddonEvent;
using HomeMix.Domain.Installations;
using HomeMix.Domain.Manifests;
using HomeMix.Domain.Packages;
using MediatR;

namespace HomeMix.Api.Tests;

/// <summary>household-events 2.8: a script tool announces events unless it is readOnly. Needs no database.</summary>
public sealed class ScriptSessionTests
{
    private const string Extra = """
        "events": { "publishes": [ { "type": "heard", "title": { "pl": "Usłyszano" } } ] },
        "jarvis": true,
        "tools": [
          { "name": "shout", "description": "Announces.", "action": "script" },
          { "name": "peek", "description": "Only reads.", "action": "script", "readOnly": true }
        ]
        """;

    [Theory]
    [InlineData("shout", null)]
    [InlineData("peek", "homemix.read_only_tool")]
    public void Only_a_writable_tool_announces_events(string tool, string? code)
    {
        var json = AddonZip.Manifest(id: "echo", extra: Extra);
        var manifest = AddonManifestParser.Parse(json).Value;
        var package = AddonPackage.Create(
            new string('a', 64), json,
            [new PackageFile("homemix.json", 100), new PackageFile("index.html", 10), new PackageFile("tools/shout.js", 10), new PackageFile("tools/peek.js", 10)],
            1024, null, null, Guid.NewGuid(), DateTimeOffset.UtcNow).Value;
        var installation = Installation.Install(
            package, InstallTarget.Household(Guid.NewGuid()),
            new Consent(["storage.household"], [], true) { Publishes = ["heard"] }, Guid.NewGuid(), DateTimeOffset.UtcNow).Value;
        var sender = new RecordingSender();
        var call = new ToolCall(
            new ToolPlace(installation, manifest, "Dom", HouseholdRole.Admin), manifest.Tools.Single(t => t.Name == tool), null,
            new Dictionary<string, JsonElement>());
        using var http = new HttpClient();
        var session = new ScriptSession(call, sender, null!, null!, http, CancellationToken.None);

        using var answer = JsonDocument.Parse(session.Call("events.publish", """["heard", "Coś"]"""));

        if (code is null)
        {
            Assert.False(answer.RootElement.TryGetProperty("error", out _));
            Assert.Equal((installation.Id, "heard"), (Assert.Single(sender.Sent).InstallationId, sender.Sent[0].Type));
        }
        else
        {
            Assert.Equal(code, answer.RootElement.GetProperty("error").GetProperty("code").GetString());
            Assert.Empty(sender.Sent);
        }
    }

    private sealed class RecordingSender : ISender
    {
        public List<PublishAddonEventCommand> Sent { get; } = [];

        public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default)
        {
            Sent.Add((PublishAddonEventCommand)(object)request);
            return Task.FromResult((TResponse)(object)Result.Ok());
        }

        public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default)
            where TRequest : IRequest => throw new NotSupportedException();

        public Task<object?> Send(object request, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamRequest<TResponse> request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
