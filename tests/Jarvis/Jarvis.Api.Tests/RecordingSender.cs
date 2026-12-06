using System.Collections.Concurrent;
using FluentResults;
using MediatR;

namespace Jarvis.Api.Tests;

/// <summary>Keeps what consumers send and answers success.</summary>
internal sealed class RecordingSender : ISender
{
    public ConcurrentQueue<object> Sent { get; } = new();

    public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default)
    {
        Sent.Enqueue(request);
        return Task.FromResult((TResponse)(object)Result.Ok());
    }

    public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default)
        where TRequest : IRequest => throw new NotSupportedException();

    public Task<object?> Send(object request, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamRequest<TResponse> request, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
}
