using MassTransit;

namespace Jarvis.Api.Tests;

/// <summary>Connects endpoints that never get ready, and counts the connections and the stops.</summary>
internal sealed class FailingConnector : IReceiveEndpointConnector
{
    public int Connected { get; private set; }

    public int Stopped { get; private set; }

    public HostReceiveEndpointHandle ConnectReceiveEndpoint(
        IEndpointDefinition definition, IEndpointNameFormatter? endpointNameFormatter = null,
        Action<IBusRegistrationContext, IReceiveEndpointConfigurator>? configureEndpoint = null) => throw new NotSupportedException();

    public HostReceiveEndpointHandle ConnectReceiveEndpoint(
        string queueName, Action<IBusRegistrationContext, IReceiveEndpointConfigurator>? configureEndpoint = null)
    {
        Connected++;
        return new Handle(() => Stopped++);
    }

    private sealed class Handle(Action stopped) : HostReceiveEndpointHandle
    {
        public IReceiveEndpoint ReceiveEndpoint => throw new NotSupportedException();

        public Task<ReceiveEndpointReady> Ready => Task.FromException<ReceiveEndpointReady>(new InvalidOperationException("no broker"));

        public Task StopAsync(CancellationToken cancellationToken = default)
        {
            stopped();
            return Task.CompletedTask;
        }
    }
}
