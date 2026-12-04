using System.Globalization;
using HomeApps.BuildingBlocks.Api.Assistant;
using HomeApps.BuildingBlocks.Api.Endpoints;
using HomeApps.BuildingBlocks.Api.Results;
using HomeApps.BuildingBlocks.Domain.Errors;
using HomeMix.Api.Requests;
using HomeMix.Application.Events;
using HomeMix.Application.Events.PublishAddonEvent;
using MediatR;

namespace HomeMix.Api.Endpoints;

/// <summary><c>events.publish</c>: an add-on announces an event it declared. Events are the add-on's own, so an assistant may too.</summary>
internal sealed class EventEndpoints : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapVersionedGroup("/homemix/api").MapPost("/installations/{id:guid}/events", async (Guid id, PublishAddonEventRequest body, HttpContext http, ISender sender, CancellationToken ct) =>
            {
                var result = await sender.Send(new PublishAddonEventCommand(id, body.Type, body.Summary, body.Data), ct);
                if (result.IsSuccess)
                {
                    return Results.Accepted();
                }

                if (result.Errors.FirstOrDefault(e => e.Metadata.ContainsKey(AddonEventErrors.RetryAfterKey)) is AppError limited)
                {
                    http.Response.Headers.RetryAfter = Convert.ToString(limited.Metadata[AddonEventErrors.RetryAfterKey], CultureInfo.InvariantCulture);
                    return Results.Problem(
                        detail: limited.Message, statusCode: StatusCodes.Status429TooManyRequests,
                        extensions: new Dictionary<string, object?> { [ResultHttpMapper.CodeExtension] = limited.Code });
                }

                return result.ToHttpResult();
            })
            .WithTags("Events")
            .AllowAssistant()
            .Produces(StatusCodes.Status202Accepted);
}
