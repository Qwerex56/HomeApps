using FluentResults;
using HomeApps.BuildingBlocks.Domain.Errors;

namespace Jarvis.Domain.Events;

public static class EventErrors
{
    public static Error InvalidQuery => new AppError(
        "jarvis.invalid_query", "The scope, household, event id or limit of the query is not valid.", ErrorKind.Validation);

    public static Error Forbidden => new AppError("jarvis.forbidden", "Only the app's own sign-in may use this.", ErrorKind.Forbidden);

    /// <summary>Households' own code: someone who is not a member learns nothing about the household.</summary>
    public static Error HouseholdNotFound => new AppError("households.not_found", "There is no such household.", ErrorKind.NotFound);
}
