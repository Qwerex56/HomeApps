using HomeApps.BuildingBlocks.Application.Messaging;

namespace Jarvis.Application.Automations.ListRuns;

public sealed record ListRunsQuery(Guid UserId, Guid AutomationId, int? Limit) : IQuery<IReadOnlyList<AutomationRunView>>;
