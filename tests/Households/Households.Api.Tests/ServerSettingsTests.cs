using System.Net;
using System.Net.Http.Json;

namespace Households.Api.Tests;

/// <summary>household-events Q1: server admins read the limit, only the server Owner changes it.</summary>
public sealed class ServerSettingsTests(HouseholdsApiFactory api) : IClassFixture<HouseholdsApiFactory>
{
    [Fact]
    public async Task Only_the_server_owner_changes_the_bus_history_limit()
    {
        using var owner = api.SignedIn(await api.UserAsync(), "Owner");
        using var admin = api.SignedIn(await api.UserAsync(), "Admin");
        using var user = api.SignedIn(await api.UserAsync());

        using var refused = await admin.PutAsJsonAsync("/admin/v1/households/settings", new { maxBusEventDays = 14 });
        using var invalid = await owner.PutAsJsonAsync("/admin/v1/households/settings", new { maxBusEventDays = 31 });
        using var saved = await owner.PutAsJsonAsync("/admin/v1/households/settings", new { maxBusEventDays = 14 });
        using var read = await admin.GetAsync("/admin/v1/households/settings");
        using var forbidden = await user.GetAsync("/admin/v1/households/settings");

        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal("household.max_bus_event_days_invalid", await invalid.CodeAsync());
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        Assert.Equal(14, (await read.ReadJsonAsync()).GetProperty("maxBusEventDays").GetInt32());
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }
}
