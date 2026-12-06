using System.Runtime.CompilerServices;
using HomeApps.BuildingBlocks.Application.Messaging;
using Jarvis.Application.Actions.Decide;
using Jarvis.Application.Common;
using Jarvis.Application.Voice.VoiceTurn;
using MediatR;

namespace Jarvis.Api.Tests;

/// <summary>The remember flag from the spoken answer reaches the decision (spec 2.13).</summary>
public sealed class VoiceTurnHandlerRememberTests
{
    private sealed class RecordingSender : ISender
    {
        public List<DecideCommand> Decided { get; } = [];

        public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default)
        {
            if (request is DecideCommand decide)
            {
                Decided.Add(decide);
            }

            return Task.FromResult((TResponse)(object)FluentResults.Result.Fail<ActionView>("none"));
        }

        public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default)
            where TRequest : IRequest => Task.CompletedTask;

        public Task<object?> Send(object request, CancellationToken cancellationToken = default) => Task.FromResult<object?>(null);

        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamRequest<TResponse> request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    [Theory]
    [InlineData("tak, nie pytaj więcej", true)]
    [InlineData("tak", false)]
    public async Task Remember_follows_the_phrase(string said, bool remember)
    {
        var sender = new RecordingSender();
        var handler = new VoiceTurnHandler(null!, sender, null!, null!, null!, null!, null!, TimeProvider.System);
        var action = Guid.NewGuid();
        var person = Guid.NewGuid();

        await handler.Handle(
            new VoiceTurnCommand(Guid.NewGuid(), null, Guid.NewGuid(), default, 16000, [action], said, Satellite: true, Speaker: person),
            CancellationToken.None);

        var decide = Assert.Single(sender.Decided);
        Assert.Equal(new DecideCommand(person, action, true, remember), decide);
    }
}
