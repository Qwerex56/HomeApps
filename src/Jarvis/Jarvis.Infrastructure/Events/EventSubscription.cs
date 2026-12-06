using System.Threading.Channels;
using Jarvis.Application.Abstractions;

namespace Jarvis.Infrastructure.Events;

/// <summary>
/// One open stream with a bounded queue. A reader too slow for a recorded event is disconnected, so it catches up from
/// the history; a live-only change is just dropped.
/// </summary>
internal sealed class EventSubscription(Guid userId, Action<EventSubscription> remove, ExternalGrant? grant = null)
    : IEventSubscription
{
    internal const int Capacity = 500;

    private readonly Channel<StreamFrame> _queue = Channel.CreateBounded<StreamFrame>(Capacity);

    // Not disposed: it has no timer, and a publisher may still close a stream that has just ended.
    private readonly CancellationTokenSource _closed = new();

    public Guid UserId => userId;

    public ExternalGrant? Grant => grant;

    public ChannelReader<StreamFrame> Reader => _queue.Reader;

    public CancellationToken Closed => _closed.Token;

    public void Write(StreamFrame frame, bool mustArrive)
    {
        if (!_queue.Writer.TryWrite(frame) && mustArrive)
        {
            Close();
        }
    }

    public void Close()
    {
        remove(this);
        _queue.Writer.TryComplete();
        _closed.Cancel();
    }

    public void Dispose() => remove(this);
}
