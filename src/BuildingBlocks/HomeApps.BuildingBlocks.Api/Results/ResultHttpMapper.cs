using FluentResults;
using HomeApps.BuildingBlocks.Application;
using HomeApps.BuildingBlocks.Domain.Errors;
using Microsoft.AspNetCore.Http;
using HttpResults = Microsoft.AspNetCore.Http.Results;

namespace HomeApps.BuildingBlocks.Api.Results;

/// <summary>
/// The one place where a <see cref="Result"/> becomes an HTTP response.
/// Success → 200/201/204. Failure: a 400 ValidationProblem when the errors name fields
/// (<see cref="ValidationErrors.FieldKey"/>); otherwise a ProblemDetails whose status comes from the first
/// <see cref="AppError"/>'s <see cref="ErrorKind"/> (with its code in <c>code</c>), or 400 for a plain error.
/// When a result carries several <see cref="AppError"/>s (e.g. every bad field of a form), all of them are listed in
/// <c>errors</c> as <c>{ code, message }</c>, so a form can mark each one.
/// </summary>
public static class ResultHttpMapper
{
    /// <summary>ProblemDetails extension carrying <see cref="AppError.Code"/>, e.g. <c>"code": "email.taken"</c>.</summary>
    public const string CodeExtension = "code";

    /// <summary>ProblemDetails extension listing every <see cref="AppError"/> when there is more than one.</summary>
    public const string ErrorsExtension = "errors";

    public static IResult ToHttpResult(this Result result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return result.IsSuccess ? HttpResults.NoContent() : ToProblem(result.Errors);
    }

    public static IResult ToHttpResult<TValue>(this Result<TValue> result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return result.IsSuccess ? HttpResults.Ok(result.Value) : ToProblem(result.Errors);
    }

    /// <summary>201 Created with a Location header built from the value, e.g. <c>id => $"/pings/{id}"</c>.</summary>
    public static IResult ToCreatedHttpResult<TValue>(this Result<TValue> result, Func<TValue, string> location)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(location);
        return result.IsSuccess ? HttpResults.Created(location(result.Value), result.Value) : ToProblem(result.Errors);
    }

    public static IResult ToProblem(IReadOnlyList<IError> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (errors.Count == 0)
        {
            throw new ArgumentException("A failed result must carry at least one error.", nameof(errors));
        }

        var fieldErrors = errors.Where(e => e.Metadata.ContainsKey(ValidationErrors.FieldKey)).ToList();
        if (fieldErrors.Count > 0)
        {
            var failures = fieldErrors
                .GroupBy(e => e.Metadata[ValidationErrors.FieldKey]?.ToString() ?? string.Empty, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.Select(e => e.Message).Distinct(StringComparer.Ordinal).ToArray(), StringComparer.Ordinal);

            return TypedResults.ValidationProblem(failures, title: "Validation failed");
        }

        var appError = errors.OfType<AppError>().FirstOrDefault();
        if (appError is null)
        {
            return HttpResults.Problem(
                detail: errors[0].Message,
                statusCode: StatusCodes.Status400BadRequest,
                title: "Request could not be processed");
        }

        var extensions = new Dictionary<string, object?> { [CodeExtension] = appError.Code };
        var appErrors = errors.OfType<AppError>().ToList();
        if (appErrors.Count > 1 || appErrors.Any(e => e.Metadata.ContainsKey(AppError.NodeIdKey)))
        {
            extensions[ErrorsExtension] = appErrors.Select(e => new ProblemError(e.Code, e.Message, e.Metadata.GetValueOrDefault(AppError.NodeIdKey) as string)).ToArray();
        }

        return HttpResults.Problem(
            detail: appError.Message,
            statusCode: StatusFor(appError.Kind),
            title: "Request could not be processed",
            extensions: extensions);
    }

    private static int StatusFor(ErrorKind kind) => kind switch
    {
        ErrorKind.Unauthorized => StatusCodes.Status401Unauthorized,
        ErrorKind.Forbidden => StatusCodes.Status403Forbidden,
        ErrorKind.NotFound => StatusCodes.Status404NotFound,
        ErrorKind.Conflict => StatusCodes.Status409Conflict,
        ErrorKind.Locked => StatusCodes.Status423Locked,
        ErrorKind.TooManyRequests => StatusCodes.Status429TooManyRequests,
        ErrorKind.BadGateway => StatusCodes.Status502BadGateway,
        _ => StatusCodes.Status400BadRequest,
    };
}

/// <summary>One entry of the <c>errors</c> extension: <c>{ "code": "...", "message": "...", "nodeId": "..." }</c>; <c>nodeId</c> only when the error names a block.</summary>
public sealed record ProblemError(
    string Code, string Message, [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? NodeId = null);
