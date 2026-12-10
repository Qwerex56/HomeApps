using System.Text.Json;
using FluentResults;
using HomeApps.BuildingBlocks.Application.Messaging;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Gateway;
using Jarvis.Domain.Automations;
using Jarvis.Domain.Events;

namespace Jarvis.Application.Automations.RunChild;

/// <summary>
/// automations 2.40: a scene never raises rights. The called automation must be switched on and approved, runs as its own
/// <see cref="Automation.EffectiveUserId"/>, and is one the scene's person may run. A refusal is an answer, not a failure,
/// so what it writes (a rejected run) is saved.
/// </summary>
internal sealed class RunChildHandler(
    IAutomationRepository automations, IHouseholdCeilings ceilings, IHouseholdRoles roles, AutomationRunner runner,
    IAutomationThrottle throttle, TimeProvider time) : ICommandHandler<RunChildCommand, ChildRunResult>
{
    public async Task<Result<ChildRunResult>> Handle(RunChildCommand command, CancellationToken cancellationToken)
    {
        var scene = await automations.FindAsync(command.SceneId, cancellationToken);
        var child = await automations.FindAsync(command.AutomationId, cancellationToken);
        if (scene is null || child is null || !Callable(scene, child))
        {
            return Refused("nie ma już tej automatyzacji.");
        }

        if (child is not { Enabled: true, ApprovalStatus: ApprovalStatus.Approved })
        {
            return Refused("automatyzacja jest wyłączona albo niezatwierdzona.");
        }

        // One only its author may run is reached only through a scene that only the same author may run.
        var role = child.HouseholdId is { } home ? await roles.GetRoleAsync(home, scene.EffectiveUserId, cancellationToken) : null;
        var allowed = child.AuthorOnlyRun
            ? scene.AuthorOnlyRun && scene.AuthorUserId == child.AuthorUserId
            : AutomationPermissions.CanRun(child, scene.EffectiveUserId, role);
        if (!allowed)
        {
            return Refused("scena nie ma prawa uruchomić tej automatyzacji.");
        }

        var graph = child.Graph;
        if (graph.Manual!.Resolve(command.Inputs) is not { } inputs)
        {
            return Refused("parametry nie pasują do automatyzacji.");
        }

        if (!throttle.TryRun(child.Id))
        {
            return Refused("automatyzacja działała zbyt często; spróbuj za minutę.");
        }

        var now = time.GetUtcNow();
        var signal = new AutomationSignal(
            Guid.CreateVersion7(now), child.Scope.ToString(), child.HouseholdId,
            child.Scope == EventScope.Account ? child.AuthorUserId : null, AutomationNotices.RunSource, "manual",
            "Uruchomienie przez scenę", nameof(EventVisibility.Member), false, now, JsonSerializer.SerializeToElement(inputs),
            Depth: command.Depth, Satellite: command.Satellite);
        var (_, entitled) = await runner.RightsAsync(child, cancellationToken);
        if (!entitled)
        {
            var rejected = await runner.RejectAsync(child, signal, command.By, AutomationNotices.ViaScene, cancellationToken, command.ParentRunId);
            return new ChildRunResult(rejected.Id, rejected.Status, new Dictionary<string, JsonElement>());
        }

        var ceiling = child.HouseholdId is { } household ? await ceilings.GetAsync(household, cancellationToken) : null;
        var (run, result) = await runner.ExecuteAsync(
            child, graph, signal, ceiling, command.By, AutomationNotices.ViaScene, cancellationToken, command.ParentRunId, command.Left);
        return new ChildRunResult(run.Id, run.Status, result.Outputs);
    }

    /// <summary>A manual automation, never a scene (2.41), of the same household or the same account.</summary>
    private static bool Callable(Automation scene, Automation child) =>
        child.Kind == AutomationKind.Automation && child.Graph.Manual is not null && child.Scope == scene.Scope
        && child.HouseholdId == scene.HouseholdId && (scene.HouseholdId is not null || child.AuthorUserId == scene.AuthorUserId);

    private static ChildRunResult Refused(string why) =>
        new(null, AutomationRunStatus.Failed, new Dictionary<string, JsonElement>(), why);
}
