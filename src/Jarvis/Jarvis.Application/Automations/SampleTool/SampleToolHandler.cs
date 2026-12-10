using System.Text.Json;
using FluentResults;
using HomeApps.BuildingBlocks.Application.Messaging;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Gateway;
using Jarvis.Domain.Automations;
using Jarvis.Domain.Events;

namespace Jarvis.Application.Automations.SampleTool;

internal sealed class SampleToolHandler(
    AutomationAccess access, IAutomationTools tools, IHouseholdCeilings ceilings, ICatalogSampleRepository samples, TimeProvider time)
    : ICommandHandler<SampleToolCommand, SampleSchemaView>
{
    private const string Reference = "automation:sample";

    public async Task<Result<SampleSchemaView>> Handle(SampleToolCommand command, CancellationToken cancellationToken)
    {
        if (command.HouseholdId is { } asked)
        {
            var member = await access.MemberAsync(asked, command.UserId, cancellationToken);
            if (member.IsFailed)
            {
                return member.ToResult();
            }
        }

        var tool = (await tools.ListAsync(command.UserId, Reference, cancellationToken)).FirstOrDefault(t => t.Name == command.Tool);
        if (tool is null)
        {
            return Result.Fail(AutomationErrors.ToolNotFound);
        }

        if (!tool.ReadOnly)
        {
            return Result.Fail(AutomationErrors.SampleMutatingForbidden);
        }

        var action = new FlowAction(FlowAction.McpTool, tool.Name, command.Args is { ValueKind: JsonValueKind.Object } args ? args : null);
        if (!CatalogToolFilter.InScope(tool, command.HouseholdId) || !ToolScope.Fits(command.HouseholdId, tool, action))
        {
            return Result.Fail(AutomationErrors.ToolNotFound);
        }

        if (command.HouseholdId is { } household && !CatalogToolFilter.Allowed(tool, await ceilings.GetAsync(household, cancellationToken)))
        {
            return Result.Fail(EventErrors.Forbidden);
        }

        ToolOutcome outcome;
        using var limit = new CancellationTokenSource(EvaluateGraph.GraphExecutor.StepTimeout, time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, limit.Token);
        try
        {
            outcome = await tools.CallAsync(
                command.UserId, tool.Name, ActionExecutor.Arguments(command.HouseholdId, action, tool), Reference, linked.Token);
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return Result.Fail(AutomationErrors.ToolUnreachable);
        }

        if (outcome.Failed)
        {
            return Result.Fail(AutomationErrors.ToolUnreachable);
        }

        var schema = SampleSchema.Of(outcome.Structured ?? Parsed(outcome.Text));
        var scope = command.HouseholdId is null ? EventScope.Account : EventScope.Household;
        var owner = command.HouseholdId ?? command.UserId;
        var sample = await samples.FindAsync(scope, owner, tool.Name, cancellationToken);
        if (sample is null)
        {
            sample = CatalogSample.Take(scope, owner, tool.Name, tool.SourceVersion, schema.GetRawText(), time.GetUtcNow());
            samples.Add(sample);
        }
        else
        {
            sample.Retake(tool.SourceVersion, schema.GetRawText(), time.GetUtcNow());
        }

        return new SampleSchemaView(tool.Name, sample.SourceVersion, schema);
    }

    /// <summary>A tool without structured content may still answer in JSON; plain text is one string.</summary>
    private static JsonElement Parsed(string text)
    {
        try
        {
            return JsonElement.Parse(text);
        }
        catch (JsonException)
        {
            return JsonSerializer.SerializeToElement(text);
        }
    }
}
