using System.Text.Json;
using Devices.Api.Mcp;
using Devices.Application.Tools.CallTool;
using FluentResults;
using MediatR;
using ModelContextProtocol.Protocol;

namespace Devices.Api.Tests;

/// <summary>The generated state and events tools answer JSON as <c>structuredContent</c>; a list goes in as <c>items</c>, other tools stay text.</summary>
public sealed class DeviceStructuredOutputTests
{
    private static async Task<CallToolResult> CallAsync(string tool, string answer)
    {
        var server = new DeviceToolsServer(new AnswerSender(answer));
        return await server.CallToolAsync(new CallToolRequestParams { Name = tool }, CancellationToken.None);
    }

    [Fact]
    public async Task A_state_answer_object_is_structured_and_text_is_kept()
    {
        var result = await CallAsync("fotel_state", """{"values":{"heating":2},"online":true}""");

        Assert.NotEqual(true, result.IsError);
        Assert.Equal("""{"values":{"heating":2},"online":true}""", Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text);
        Assert.Equal(2, result.StructuredContent!.Value.GetProperty("values").GetProperty("heating").GetInt32());
    }

    [Fact]
    public async Task An_events_list_is_wrapped_as_items_in_structured_content()
    {
        var result = await CallAsync("fotel_events", """[{"name":"button","occurredAt":"2026-12-10T10:00:00Z","data":{}}]""");

        var items = result.StructuredContent!.Value.GetProperty("items");
        Assert.Equal(JsonValueKind.Array, items.ValueKind);
        Assert.Equal("button", items[0].GetProperty("name").GetString());
    }

    [Fact]
    public async Task A_tool_that_is_not_described_gets_no_structured_content()
    {
        var result = await CallAsync("fotel_set", """{"values":{"heating":2}}""");

        Assert.Null(result.StructuredContent);
    }

    [Fact]
    public async Task Plain_text_from_a_described_tool_gets_no_structured_content()
    {
        var result = await CallAsync("fotel_state", "Fotel is off.");

        Assert.Null(result.StructuredContent);
    }

    private sealed class AnswerSender(string answer) : ISender
    {
        public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default)
        {
            if (request is not CallToolCommand)
            {
                throw new NotSupportedException();
            }

            object result = FluentResults.Result.Ok(answer);
            return Task.FromResult((TResponse)result);
        }

        public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default)
            where TRequest : IRequest => throw new NotSupportedException();

        public Task<object?> Send(object request, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamRequest<TResponse> request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
