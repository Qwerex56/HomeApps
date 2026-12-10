using Jarvis.Application.Abstractions;
using Jarvis.Infrastructure.Brain;
using Microsoft.Extensions.Options;

namespace Jarvis.Infrastructure.Automations;

/// <summary>
/// The chat brain's tool loop with the automation's own tools: nothing goes through the gateway's endpoint, so the model
/// sees exactly the offered tools and each call comes back to the automation's checks.
/// </summary>
internal sealed class AutomationBrainRunner(OpenAiChatBrain brain, IOptions<OpenAiChatOptions> options) : IAutomationBrainRunner
{
    public async Task<BrainFinished> RunAsync(AutomationBrainRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var readOnly = request.Tools.Where(t => t.ReadOnly).Select(t => t.Name).ToHashSet(StringComparer.Ordinal);
        var tools = OpenAiChatBrain.ToolList(request.Tools.Select(t => (t.Name, t.Description, t.InputSchema)));
        await foreach (var said in brain.LoopAsync(
            request.Chain, OpenAiChatBrain.Messages(request.SystemPrompt, request.Prompt), tools, readOnly, request.Call,
            options.Value.MaxTurns, cancellationToken))
        {
            if (said is BrainFinished finished)
            {
                return finished;
            }
        }

        return new BrainFinished(OpenAiChatBrain.Unavailable, null, null);
    }
}
