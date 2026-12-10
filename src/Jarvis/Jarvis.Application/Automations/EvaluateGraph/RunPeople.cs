namespace Jarvis.Application.Automations.EvaluateGraph;

/// <summary>Who a run is about: who started it and how, and the names <c>household.name</c> and <c>me.name</c> give.</summary>
internal sealed record RunPeople(Guid? By = null, string? Via = null, string? Household = null, string? Name = null);
