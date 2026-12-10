using HomeApps.BuildingBlocks.Api.Auth;
using Jarvis.Application.Gateway;
using Jarvis.Infrastructure.Gateway;
using Microsoft.Net.Http.Headers;

namespace Jarvis.Api.Gateway;

/// <summary>
/// Who called the gateway, and the token the sources get for them: a delegated token (<c>act</c>) passes as it is
/// (JARVIS's own loop); any other token, a connected app's or a person's own, is exchanged for one, so every source
/// sees an assistant acting for the person (JV3, JV13).
/// </summary>
internal sealed class Caller(IHttpContextAccessor accessor, IDelegation delegation)
{
    public const string DirectClient = "direct";

    private string? _token;

    public Guid UserId => Guid.Parse(User.FindFirst(ClaimNames.Subject)!.Value);

    /// <summary>JARVIS's own run (<see cref="RunHeader"/>): only with a delegated token, which only JARVIS and Auth make.</summary>
    public Guid? RunId =>
        User.HasClaim(c => c.Type == ClaimNames.Actor)
        && Guid.TryParse(Context.Request.Headers[RunHeader.Name].ToString(), out var run) ? run : null;

    /// <summary>The client id from the token or "direct" when none is set.</summary>
    public string ClientId => User.FindFirst(ClaimNames.ClientId)?.Value ?? DirectClient;

    /// <summary>The household a satellite's own token is fixed to (<c>household_id</c>); such a caller acts only there.</summary>
    public Guid? HouseholdClaim =>
        Guid.TryParse(User.FindFirst(ClaimNames.Household)?.Value, out var household) ? household : null;

    /// <summary>A delegated token (<c>act</c>): JARVIS's own run or a satellite, never a connected app.</summary>
    public bool Delegated => User.HasClaim(c => c.Type == ClaimNames.Actor);

    /// <summary>A token acting for an automation or a scene (<c>act.sub</c> = <c>automation:*</c> / <c>scene:*</c>).</summary>
    public bool IsAutomationActor => ActsForAutomation(User);

    internal static bool ActsForAutomation(System.Security.Claims.ClaimsPrincipal principal) =>
        principal.FindAll(ClaimNames.Actor).Any(c => ActorSubject(c.Value) is { } sub
            && (sub.StartsWith("automation:", StringComparison.Ordinal) || sub.StartsWith("scene:", StringComparison.Ordinal)));

    private static string? ActorSubject(string actor)
    {
        try
        {
            using var json = System.Text.Json.JsonDocument.Parse(actor);
            return json.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object
                && json.RootElement.TryGetProperty("sub", out var sub) && sub.ValueKind == System.Text.Json.JsonValueKind.String
                ? sub.GetString()
                : null;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    public System.Security.Claims.ClaimsPrincipal Principal => User;

    private HttpContext Context =>
        accessor.HttpContext ?? throw new InvalidOperationException("The gateway runs only inside an HTTP request.");

    private System.Security.Claims.ClaimsPrincipal User => Context.User;

    public async Task<string> SourceTokenAsync(CancellationToken cancellationToken)
    {
        if (_token is not null)
        {
            return _token;
        }

        if (User.HasClaim(c => c.Type == ClaimNames.Actor))
        {
            _token = Context.Request.Headers[HeaderNames.Authorization].ToString()["Bearer ".Length..].Trim();
            return _token;
        }

        var client = ClientId;
        _token = await delegation.TokenForAsync(UserId, "mcp", client, cancellationToken);
        return _token;
    }
}
