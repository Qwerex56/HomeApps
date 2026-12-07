using FluentResults;
using HomeApps.BuildingBlocks.Api.Assistant;
using HomeApps.BuildingBlocks.Api.Auth;
using HomeApps.BuildingBlocks.Api.Endpoints;
using HomeApps.BuildingBlocks.Api.Results;
using HomeApps.BuildingBlocks.Application.Abstractions;
using Jarvis.Api.Requests;
using Jarvis.Infrastructure.Brain;

namespace Jarvis.Api.Endpoints;

/// <summary>
/// jarvis-model-per-scope 2.6-2.13: the model of a household and of a person, and the consent of a member's computer.
/// A person's own first-party token only: an assistant's or a satellite's token is refused, reads included.
/// </summary>
internal sealed class ScopedLlmSettingsEndpoints : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        var api = app.MapVersionedGroup("/jarvis/api").MapGroup(string.Empty).WithTags("JARVIS").RequireFirstParty().DenyAssistant()
            .AddEndpointFilter(async (context, next) =>
                context.HttpContext.User.HasClaim(c => c.Type == ClaimNames.Household)
                    ? Results.StatusCode(StatusCodes.Status403Forbidden)
                    : await next(context));

        var home = api.MapGroup("/households/{householdId:guid}/llm-settings");
        home.MapGet("/", async (Guid householdId, ICurrentUser user, ScopedLlmSettingsService service, CancellationToken ct) =>
            (await service.GetHouseholdAsync(householdId, user.RequiredUserId, ct)).ToHttpResult())
            .Produces<HouseholdLlmSettingsView>();
        home.MapPut("/", async (Guid householdId, SaveHouseholdLlmSettingsRequest body, ICurrentUser user, ScopedLlmSettingsService service, CancellationToken ct) =>
            (await service.SaveHouseholdAsync(householdId, user.RequiredUserId, new ScopedLlmInput(
                body.Mode, body.BaseUrl, body.Model, body.ApiKey, body.TimeoutSeconds, body.OnlyHouseholdOrServer, body.DesktopUserId), ct)).ToHttpResult())
            .Produces<HouseholdLlmSettingsView>();
        home.MapPost("/test", async (Guid householdId, TestLlmSettingsRequest? body, ICurrentUser user, ScopedLlmSettingsService service, CancellationToken ct) =>
            (await service.TestHouseholdAsync(householdId, user.RequiredUserId, Draft(body), ct)).ToHttpResult())
            .Produces<LlmCheckResult>();

        var account = api.MapGroup("/account/llm-settings");
        account.MapGet("/", async (ICurrentUser user, ScopedLlmSettingsService service, CancellationToken ct) =>
            Results.Ok(await service.GetAccountAsync(user.RequiredUserId, ct)))
            .Produces<AccountLlmSettingsView>();
        account.MapPut("/", async (SaveAccountLlmSettingsRequest body, ICurrentUser user, ScopedLlmSettingsService service, CancellationToken ct) =>
            (await service.SaveAccountAsync(user.RequiredUserId, new ScopedLlmInput(
                body.Mode, body.BaseUrl, body.Model, body.ApiKey, body.TimeoutSeconds, false, null), ct)).ToHttpResult())
            .Produces<AccountLlmSettingsView>();
        account.MapPost("/test", async (TestLlmSettingsRequest? body, ICurrentUser user, ScopedLlmSettingsService service, CancellationToken ct) =>
            (await service.TestAccountAsync(user.RequiredUserId, Draft(body), ct)).ToHttpResult())
            .Produces<LlmCheckResult>();

        account.MapGet("/desktop-consents", async (ICurrentUser user, ScopedLlmSettingsService service, CancellationToken ct) =>
            Results.Ok(await service.ListConsentsAsync(user.RequiredUserId, ct)))
            .Produces<IReadOnlyList<DesktopConsentView>>();
        account.MapPost("/desktop-consents/{householdId:guid}", async (Guid householdId, DecideDesktopConsentRequest body, ICurrentUser user, ScopedLlmSettingsService service, CancellationToken ct) =>
            (await service.DecideConsentAsync(householdId, user.RequiredUserId, body.Approve, ct)).ToHttpResult())
            .Produces<DesktopConsentView>();
        account.MapDelete("/desktop-consents/{householdId:guid}", async (Guid householdId, ICurrentUser user, ScopedLlmSettingsService service, CancellationToken ct) =>
        {
            var revoked = await service.RevokeConsentAsync(householdId, user.RequiredUserId, ct);
            return revoked.IsSuccess ? Results.NoContent() : Result.Fail(revoked.Errors).ToHttpResult();
        })
        .Produces(StatusCodes.Status204NoContent);
    }

    private static ScopedLlmInput? Draft(TestLlmSettingsRequest? body) =>
        body is null ? null : new ScopedLlmInput(body.Mode, body.BaseUrl, body.Model, body.ApiKey, body.TimeoutSeconds, false, body.DesktopUserId);
}
