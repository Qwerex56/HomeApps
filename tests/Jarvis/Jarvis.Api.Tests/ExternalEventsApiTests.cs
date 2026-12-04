using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using HomeApps.BuildingBlocks.Testing;

namespace Jarvis.Api.Tests;

/// <summary>household-events S4 over HTTP: the gateway for connected apps.</summary>
[Collection(nameof(JarvisCollection))]
public sealed class ExternalEventsApiTests(JarvisFactory factory)
{
    private readonly Guid _person = Guid.NewGuid();

    [Fact]
    public async Task Consent_decides_what_an_app_may_do_and_it_never_publishes()
    {
        var bare = factory.CreateClient(App());
        var reader = factory.CreateClient(App(new Claim("ev_read", "true"), new Claim("ev_acc", "true")));
        var own = factory.CreateClient(TestJwt.CreateTokenWithClient(_person, "web"));

        Assert.Equal(HttpStatusCode.Forbidden, (await bare.GetAsync("/jarvis/events")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await own.GetAsync("/jarvis/events")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync("/jarvis/events")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PostAsJsonAsync("/jarvis/events", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync("/jarvis/events/webhooks")).StatusCode);
    }

    [Fact]
    public async Task A_webhook_needs_a_public_address_on_the_approved_host()
    {
        var app = factory.CreateClient(App(new Claim("ev_wh", "true"), new Claim("ev_acc", "true"), new Claim("ev_wh_host", "agent.example.com")));

        Task<HttpResponseMessage> Register(string url) => app.PostAsJsonAsync("/jarvis/events/webhooks", new { url, scope = "account" });

        Assert.Equal(HttpStatusCode.BadRequest, (await Register("http://127.0.0.1/h")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Register("https://169.254.169.254/h")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Register("https://other.example.com/h")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Register("https://agent.example.com/h")).StatusCode);
    }

    private string App(params Claim[] claims) =>
        TestJwt.CreateAppToken(_person, JarvisFactory.Resource, "app_agent", [new Claim("sid", Guid.NewGuid().ToString()), .. claims]);
}
