using System.Threading.Channels;

namespace Jarvis.Application.Abstractions;

/// <summary>One open live stream of a person.</summary>
public interface IEventSubscription : IDisposable
{
    ChannelReader<StreamFrame> Reader { get; }

    /// <summary>Cancelled when the server ends the stream: the person's access changed, or the reader fell behind.</summary>
    CancellationToken Closed { get; }
}
