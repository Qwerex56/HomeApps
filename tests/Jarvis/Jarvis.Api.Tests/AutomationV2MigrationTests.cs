using System.Text.Json;
using Jarvis.Domain.Automations;
using Jarvis.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Jarvis.Api.Tests;

/// <summary>automations 2.4 against Postgres: a flow of the first version becomes a graph and keeps what it had confirmed.</summary>
[Collection(nameof(JarvisCollection))]
public sealed class AutomationV2MigrationTests(JarvisFactory factory)
{
    private const string Before = "20261207200532_AddScopedLlmSettings";

    private static readonly Guid Confirmed = Guid.NewGuid();
    private static readonly Guid Unconfirmed = Guid.NewGuid();

    [Fact]
    public async Task First_version_flows_become_graphs_and_a_confirmation_survives_only_where_it_was_given()
    {
        string actions;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            actions = JsonSerializer.Serialize(
                new FlowActions(
                    [new FlowAction(FlowAction.McpTool, "device_thermostat_set", JsonSerializer.SerializeToElement(new { target = 21 })),
                     new FlowAction(FlowAction.Notification, Notify: new FlowNotify([Guid.NewGuid()], "t", "b"))],
                    [new FlowAction(FlowAction.WebhookCall, Webhook: new FlowWebhook("https://example.com/h"))]),
                FlowDefinition.Json);
            var main = scope.ServiceProvider.GetRequiredService<JarvisDbContext>();
            var cs = new NpgsqlConnectionStringBuilder(main.Database.GetConnectionString()) { Database = "jarvis_v2_migration" }.ConnectionString;
            await using var db = new JarvisDbContext(new DbContextOptionsBuilder<JarvisDbContext>().UseNpgsql(cs).Options, new NoPublisher());
            await db.Database.EnsureDeletedAsync();
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync(Before);

            var hash = FlowDefinition.Hash(actions);
            await InsertAsync(db, Confirmed, actions, hash);
            await InsertAsync(db, Unconfirmed, actions, null);
            await migrator.MigrateAsync();

            var rows = await db.Database.SqlQueryRaw<Row>(
                """SELECT "Id", "GraphJson"::text AS "Graph", "ConfirmedActionsHash" AS "Hash" FROM "Automations" """).ToListAsync();
            var kept = rows.Single(r => r.Id == Confirmed);
            var graph = JsonSerializer.Deserialize<AutomationGraph>(kept.Graph, FlowDefinition.Json)!;

            Assert.Empty(GraphValidator.Validate(graph));
            Assert.Equal(["trigger", "condition", "then_1", "then_2", "else_1"], graph.Nodes.Select(n => n.Id));
            Assert.Equal(
                [GraphEdge.Out, GraphEdge.True, GraphEdge.True, GraphEdge.False], graph.Edges.Select(e => e.FromPort));
            Assert.Equal(["then_1", "then_2"], graph.Levels()[1].Where(n => n.Id.StartsWith("then", StringComparison.Ordinal)).Select(n => n.Id));
            Assert.Equal("device_thermostat_set", graph.Actions().Then[0].Tool);
            Assert.Equal("https://example.com/h", graph.Actions().Else.Single().Webhook!.Url);
            Assert.Equal(hash, FlowDefinition.Hash(JsonSerializer.Serialize(graph.Actions(), FlowDefinition.Json)));
            Assert.Equal(hash, kept.Hash);
            Assert.Null(rows.Single(r => r.Id == Unconfirmed).Hash);
            await db.Database.EnsureDeletedAsync();
        }
    }

    private static Task<int> InsertAsync(JarvisDbContext db, Guid id, string actions, string? hash) => db.Database.ExecuteSqlRawAsync(
        """
        INSERT INTO "Automations" ("Id","Scope","HouseholdId","AuthorUserId","EffectiveUserId","Name","Enabled","ApprovalStatus",
          "TriggerJson","ConditionJson","ActionsJson","ConfirmedActionsHash","ConsecutiveFailures","DisabledByFailures","CreatedAt","UpdatedAt")
        VALUES ({0},'Household',{1},{2},{2},'a',true,'Approved',
          '{{"scope":"Household","source":"devices","eventType":"device.state","field":"temperature","edge":"fellTo"}}'::jsonb,
          '{{"op":"and","rules":[{{"field":"temperature","cmp":"lt","value":19}}]}}'::jsonb,
          {3}::jsonb,NULLIF({4}, ''),0,false,now(),now())
        """,
        id, Guid.NewGuid(), Guid.NewGuid(), actions, hash ?? string.Empty);

    public sealed record Row(Guid Id, string Graph, string? Hash);
}
