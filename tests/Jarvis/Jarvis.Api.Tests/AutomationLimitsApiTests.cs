using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HomeApps.BuildingBlocks.Testing;
using Jarvis.Application.Abstractions;
using Jarvis.Domain.Events;
using Microsoft.Extensions.DependencyInjection;

namespace Jarvis.Api.Tests;

/// <summary>automations 2.18: the Owner's limits and the counting in the database.</summary>
[Collection(nameof(JarvisCollection))]
public sealed class AutomationLimitsApiTests(JarvisFactory factory)
{
    private const string Url = "/jarvis/api/v1/admin/llm-settings/automation-limits";

    [Fact]
    public async Task Only_the_owner_changes_the_limits()
    {
        var owner = factory.CreateAuthenticatedClient(Guid.NewGuid(), null, "Owner");
        var admin = factory.CreateAuthenticatedClient(Guid.NewGuid(), null, "Admin");
        var body = new { householdDaily = 0, accountDaily = 3, timeoutSeconds = 45, dailyBudgetUsd = 1.5m };

        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PutAsJsonAsync(Url, body)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PutAsJsonAsync(Url, new { householdDaily = 1, accountDaily = 1, timeoutSeconds = 600 })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.PutAsJsonAsync(Url, body)).StatusCode);
        using var read = JsonDocument.Parse(await admin.GetStringAsync(Url));
        Assert.Equal(0, read.RootElement.GetProperty("householdDaily").GetInt32());
        Assert.Equal(45, read.RootElement.GetProperty("timeoutSeconds").GetInt32());
        await owner.PutAsJsonAsync(Url, new { householdDaily = 50, accountDaily = 20, timeoutSeconds = 30 });
    }

    [Fact]
    public async Task Calls_are_counted_up_to_the_limit_and_costs_add_to_the_day()
    {
        using var scope = factory.Services.CreateScope();
        var usage = scope.ServiceProvider.GetRequiredService<IAutomationJarvisUsageRepository>();
        var runs = scope.ServiceProvider.GetRequiredService<IRunRepository>();
        var home = Guid.NewGuid();
        var day = DateOnly.FromDateTime(DateTime.UtcNow);
        var midnight = new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero);
        var before = await runs.CostSinceAsync(midnight, CancellationToken.None);

        Assert.True(await usage.TryUseAsync(EventScope.Household, home, day, 2, CancellationToken.None));
        Assert.False(await usage.IsUsedUpAsync(EventScope.Household, home, day, 2, CancellationToken.None));
        Assert.True(await usage.TryUseAsync(EventScope.Household, home, day, 2, CancellationToken.None));
        Assert.False(await usage.TryUseAsync(EventScope.Household, home, day, 2, CancellationToken.None));
        Assert.True(await usage.IsUsedUpAsync(EventScope.Household, home, day, 2, CancellationToken.None));
        await usage.AddCostAsync(EventScope.Household, home, day, 0.25m, CancellationToken.None);
        Assert.Equal(before + 0.25m, await runs.CostSinceAsync(midnight, CancellationToken.None));
    }
}
