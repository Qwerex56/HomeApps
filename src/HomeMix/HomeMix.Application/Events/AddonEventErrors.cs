using FluentResults;
using HomeApps.BuildingBlocks.Domain.Errors;

namespace HomeMix.Application.Events;

public static class AddonEventErrors
{
    /// <summary>Metadata key of <see cref="RateLimited"/>: whole seconds until the next announcement is taken.</summary>
    public const string RetryAfterKey = "RetryAfterSeconds";

    public const string RateLimitedCode = "rate_limited";

    public static Error NotFound => new AppError("homemix.not_found", "This add-on is not installed here.", ErrorKind.NotFound);

    public static Error Forbidden => new AppError("homemix.forbidden", "Guests may not announce a household's events.", ErrorKind.Forbidden);

    public static Error Invalid(string message) => new AppError("homemix.invalid_event", message, ErrorKind.Validation);

    public static Error Undeclared(string type) => new AppError(
        "homemix.undeclared_event", $"The add-on did not declare the event '{type}'.", ErrorKind.Validation);

    /// <summary>The API answers it with 429 and <c>Retry-After</c>.</summary>
    public static Error RateLimited(int retryAfterSeconds)
    {
        var error = new AppError(RateLimitedCode, $"Too many events from this add-on; try again in {retryAfterSeconds} s.", ErrorKind.Conflict);
        error.Metadata.Add(RetryAfterKey, retryAfterSeconds);
        return error;
    }
}
