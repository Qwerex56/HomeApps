using HomeApps.BuildingBlocks.Application.Abstractions;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Common;
using Jarvis.Application.Gateway;
using Jarvis.Domain.Runs;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using Jarvis.Application.Runs.Ask;

namespace Jarvis.Application.Runs;

/// <summary>
/// The agent loop around the brain: the switch and the budget first (no model when refused), then the run is saved,
/// so the gateway can log the tool calls into it while the brain works, and finished with the answer and its cost.
/// The actions come from what the gateway logged, whoever the brain is. With a stream id the answer's pieces go to
/// <see cref="IRunFeed"/> as they come (the account's conversation, SSE). Shared by <c>/ask</c>, the conversations and
/// the channels; the caller's command saves the finished run.
/// </summary>
internal sealed partial class Agent(
    IRunRepository runs,
    IToolCallRepository calls,
    IUnitOfWork unitOfWork,
    IDelegation delegation,
    IAssistantBrain brain,
    IOptions<AssistantOptions> options,
    TimeProvider time,
    IRunFeed feed,
    IHouseholdCeilings ceilings,
    IHouseholdDevices householdDevices,
    IModelChainResolver chains,
    IAutomationJarvisUsageRepository usage,
    ILogger<Agent> logger)
{
    public async Task<AnswerView> RunAsync(AskCommand command, Guid? streamId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var (refusal, chain, serverBudgetSpent) = await PrepareAsync(command, cancellationToken);
        if (refusal is not null)
        {
            var refused = AssistantRun.Refuse(command.UserId, command.Channel, command.Reference, command.HouseholdId, command.Text, refusal, time, command.Satellite);
            runs.Add(refused);
            return new AnswerView(refused.Id, refusal, []);
        }

        var run = AssistantRun.Start(command.UserId, command.Channel, command.Reference, command.HouseholdId, command.Text, time, command.Satellite);
        runs.Add(run);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        if (streamId is { } stream)
        {
            feed.Link(stream, run.Id);
        }

        try
        {
            var token = await delegation.TokenForAsync(command.UserId, command.Channel, $"run:{run.Id}", cancellationToken);
            var prompt = Prompts.User(command.Text, command.HouseholdId, command.Context, time.GetLocalNow(), await DevicesAsync(command.HouseholdId, command.UserId, cancellationToken));
            await foreach (var said in brain.RunAsync(new BrainRequest(run.Id, Prompts.SystemFor(command.Channel), prompt, token, chain), cancellationToken))
            {
                if (said is BrainText piece)
                {
                    feed.Publish(run.Id, new RunText(piece.Text));
                }
                else if (said is BrainFinished finished)
                {
                    // The server's model was left out for the budget and every own model failed: that is what the person is told.
                    if (serverBudgetSpent && finished.ModelSource is null)
                    {
                        run.Finish(Answers.BudgetSpent, null, null, null, null, time);
                    }
                    else
                    {
                        run.Finish(finished.Text, finished.Model, finished.CostUsd, finished.ModelSource, finished.FallbackNote, time);
                    }
                }
            }

            run.Fail(Answers.Broken, time);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogRunFailed(run.Id, exception);
            run.Fail(Answers.Broken, time);
        }

        var now = time.GetUtcNow();
        var actions = (await calls.ListForRunAsync(run.Id, cancellationToken))
            .Where(c => !c.ReadOnly)
            .Select(c => ActionView.From(c, now))
            .ToList();
        return new AnswerView(run.Id, run.Response ?? Answers.Broken, actions, run.Model, run.FallbackNote);
    }

    /// <summary>
    /// "Urządzenia w tym domu" (H-3c): only in a household context, and only while the household lets JARVIS use Devices (H-2); what Devices cannot say leaves it out.
    /// </summary>
    private async Task<string?> DevicesAsync(Guid? householdId, Guid userId, CancellationToken cancellationToken)
    {
        if (householdId is not { } household)
        {
            return null;
        }

        var ceiling = await ceilings.GetAsync(household, cancellationToken);
        if (!ceiling.Enabled || !ceiling.Devices)
        {
            return null;
        }

        return await householdDevices.ListAsync(household, userId, cancellationToken) is { } devices ? DevicesSection.Build(devices) : null;
    }

    /// <summary>
    /// The refusal (no model is asked) or the chain of models that may answer. The daily budget concerns only the server's
    /// model: when spent it leaves the chain, and a household's or account's model still answers.
    /// </summary>
    private async Task<(string? Refusal, IReadOnlyList<ResolvedModelTarget> Chain, bool ServerBudgetSpent)> PrepareAsync(AskCommand command, CancellationToken cancellationToken)
    {
        // H-2: the household's JARVIS speaks on its satellites only while it is on; no model, no tools.
        if (command is { Satellite: true, HouseholdId: { } household })
        {
            var ceiling = await ceilings.GetAsync(household, cancellationToken);
            if (ceiling.SettingsUnavailable)
            {
                return (Answers.HouseholdUnavailable, [], false);
            }

            if (!ceiling.Enabled)
            {
                return (Answers.HouseholdOff, [], false);
            }
        }

        var settings = options.Value;
        if (!settings.Enabled)
        {
            return (Answers.SwitchedOff, [], false);
        }

        var budgetSpent = false;
        var chain = (await chains.ResolveAsync(command.UserId, command.HouseholdId, command.AnonymousSatellite, cancellationToken)).ToList();
        if (!await brain.IsReadyAsync(cancellationToken))
        {
            chain.RemoveAll(t => t.Kind == ScopeKind.Server);
        }

        if (chain.Count == 0)
        {
            return (Answers.SwitchedOff, [], false);
        }

        // automations 2.18: the Owner's saved budget wins over the configured one; its day is the UTC day.
        if (chain.Exists(t => t.Kind == ScopeKind.Server)
            && ((await usage.LimitsAsync(cancellationToken)).DailyBudgetUsd ?? settings.DailyBudgetUsd) is { } budget)
        {
            var midnight = new DateTimeOffset(time.GetUtcNow().UtcDateTime.Date, TimeSpan.Zero);
            if (await runs.CostSinceAsync(midnight, cancellationToken) >= budget)
            {
                budgetSpent = true;
                chain.RemoveAll(t => t.Kind == ScopeKind.Server);
                if (chain.Count == 0)
                {
                    return (Answers.BudgetSpent, [], true);
                }
            }
        }

        return (null, chain, budgetSpent);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "JARVIS run {RunId} failed.")]
    private partial void LogRunFailed(Guid runId, Exception exception);
}
