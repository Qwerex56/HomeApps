using Jarvis.Application.Abstractions;

namespace Jarvis.Api.Tests;

/// <summary>A model for "Ask Jarvis" blocks: keeps what it was asked and may call the offered tools.</summary>
internal sealed class FakeAutomationBrain : IAutomationBrainRunner
{
    public List<AutomationBrainRequest> Requests { get; } = [];

    public Func<AutomationBrainRequest, CancellationToken, Task<BrainFinished>> Answer { get; set; } =
        (_, _) => Task.FromResult(new BrainFinished("gotowe", "test", null, "Server"));

    public Task<BrainFinished> RunAsync(AutomationBrainRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        return Answer(request, cancellationToken);
    }
}
