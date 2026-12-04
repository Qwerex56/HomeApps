using System.Security.Cryptography;
using System.Text;
using HomeApps.BuildingBlocks.Api.Endpoints;
using HomeApps.BuildingBlocks.Api.Results;
using HomeMix.Application.Events;
using HomeMix.Application.Events.GetEventCatalog;
using MediatR;

namespace HomeMix.Api.Endpoints;

/// <summary>
/// Service to service, inside the Docker network (like Households' <c>/internal/*</c>): the JARVIS service client proves itself with
/// <c>X-Client-Id</c>/<c>X-Client-Secret</c> (<c>HomeMix:Internal:ClientId</c>/<c>ClientSecret</c>, compared in constant time).
/// Not reachable through the gateway; no secret configured means always 401.
/// </summary>
internal sealed class InternalEventsEndpoints : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapVersionedGroup("/internal").MapGet("/homemix/events/catalog", async (Guid? householdId, Guid? userId, HttpRequest request, IConfiguration configuration, ISender sender, CancellationToken ct) =>
                Authorized(request, configuration.GetSection("HomeMix:Internal"))
                    ? (await sender.Send(new GetEventCatalogQuery(householdId, userId), ct)).ToHttpResult()
                    : Results.Unauthorized())
            .AllowAnonymous()
            .WithTags("Internal")
            .Produces<IReadOnlyList<AddonEventSchemaView>>();

    private static bool Authorized(HttpRequest request, IConfigurationSection client)
    {
        var clientId = client["ClientId"];
        var secret = client["ClientSecret"];
        return !string.IsNullOrEmpty(clientId) && !string.IsNullOrEmpty(secret)
            && Same(clientId, request.Headers["X-Client-Id"].ToString()) && Same(secret, request.Headers["X-Client-Secret"].ToString());
    }

    private static bool Same(string expected, string given) =>
        CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(expected)), SHA256.HashData(Encoding.UTF8.GetBytes(given)));
}
