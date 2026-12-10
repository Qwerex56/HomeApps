using System.Text.Json;
using HomeApps.Contracts.Devices;
using HomeApps.Contracts.Households;
using HomeApps.Contracts.Notifications;
using Jarvis.Application.Accounts.ForgetUser;
using Jarvis.Application.Events;
using Jarvis.Application.Events.RecordBusEvent;
using Jarvis.Application.Gateway;
using Jarvis.Application.Housekeeping.ApplyRetention;
using Jarvis.Domain.Events;
using Jarvis.Infrastructure.Events;
using MassTransit;
using MassTransit.Testing;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Jarvis.Api.Tests;

/// <summary>household-events S1 without a database: the event's rules, the core consumer and the plugin bridge.</summary>
public sealed class BusEventUnitTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 20, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_recorded_event_is_cut_cleaned_and_expires_by_its_scope()
    {
        var household = BusEvent.Record(EventScope.Household, Guid.NewGuid(), null, "devices", "device.event.button",
            "a\n" + new string('b', 300), EventVisibility.Member, false, "not json", Now.AddHours(1).ToOffset(TimeSpan.FromHours(1)), Now);
        var account = BusEvent.Record(EventScope.Account, Guid.NewGuid(), Guid.NewGuid(), "accounts", "account.disabled",
            "x", EventVisibility.OwnerOnly, false, "{}", Now, Now);

        Assert.Equal(BusEvent.MaxSummaryLength, household.Summary.Length);
        Assert.StartsWith("a b", household.Summary, StringComparison.Ordinal);
        Assert.Null(household.DataJson);
        Assert.Equal((Now, TimeSpan.Zero, Now.AddDays(30)), (household.OccurredAt, household.OccurredAt.Offset, household.ExpiresAt));
        Assert.Null(account.HouseholdId);
        Assert.Equal(Now.AddDays(7), account.ExpiresAt);
    }

    [Fact]
    public async Task Retention_follows_each_households_days_and_waits_while_households_is_silent()
    {
        var (week, month, silent) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var events = new FakeBusEventRepository();
        foreach (var household in new[] { week, month, silent })
        {
            events.Add(BusEvent.Record(EventScope.Household, household, null, "devices", "t", "s", EventVisibility.Member, false, null, Now.AddDays(-10), Now.AddDays(-10)));
        }

        var ceilings = new FakeCeilings();
        ceilings.Set[week] = HouseholdCeiling.Closed;
        ceilings.Set[month] = HouseholdCeiling.Closed with { BusEventDays = 30 };
        ceilings.Set[silent] = HouseholdCeiling.Unavailable;
        var handler = new ApplyRetentionHandler(new FakeRunRepository(), new DecideHandlerTests.NoConversations(), events, ceilings, new FakeAutomationRepository(), new FixedTime(Now));

        await handler.Handle(new ApplyRetentionCommand(), CancellationToken.None);

        Assert.Equal([month, silent], events.Events.Select(e => e.HouseholdId!.Value));
    }

    [Theory]
    [InlineData("HomeApps.Todo.Contracts.TaskCompleted", "HomeApps.Todo.Contracts:TaskCompleted")]
    [InlineData("HomeApps.Contracts.Assistant.AssistantInvoked", null)]
    [InlineData("HomeApps.Contracts.Notifications.NotificationRequested", null)]
    public void Only_plugins_own_messages_are_bound(string type, string? exchange) =>
        Assert.Equal(exchange, PluginEventTranslation.ExchangeOf(type));

    [Fact]
    public void A_plugin_events_data_keeps_identifiers_only()
    {
        var (household, task, by) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var message = JsonSerializer.SerializeToElement(new
        {
            taskId = task, householdId = household, completedBy = by, title = "tajne", count = 3,
            nested = new { note = "tajne" }, names = new List<string> { "Ewa" },
        });

        var command = PluginEventTranslation.From("todo", "HomeApps.Todo.Contracts.TaskCompleted", message, Now)!;

        var data = JsonSerializer.Deserialize<Dictionary<string, Guid>>(command.DataJson!)!;
        Assert.Equal("completedBy,householdId,taskId", string.Join(',', data.Keys.Order(StringComparer.Ordinal)));
        Assert.Equal((task, household, by), (data["taskId"], data["householdId"], data["completedBy"]));
        Assert.DoesNotContain("tajne", command.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void A_plugin_message_naming_a_person_never_reaches_the_household()
    {
        var (household, user) = (Guid.NewGuid(), Guid.NewGuid());
        RecordBusEventCommand? Translate(object message) =>
            PluginEventTranslation.From("notes", "Notes.NoteAdded", JsonSerializer.SerializeToElement(message), Now);

        var personal = Translate(new { householdId = household, userId = user })!;
        var shared = Translate(new { householdId = household, userId = (Guid?)null })!;

        Assert.Equal((EventScope.Account, (Guid?)null, (Guid?)user, EventVisibility.OwnerOnly), (personal.Scope, personal.HouseholdId, personal.UserId, personal.Visibility));
        Assert.Equal((EventScope.Household, (Guid?)household, (Guid?)null, EventVisibility.Member), (shared.Scope, shared.HouseholdId, shared.UserId, shared.Visibility));
        Assert.Null(Translate(new { householdId = household, userId = "someone" }));
        Assert.Null(Translate(new { householdId = household, userId = Guid.Empty }));
        Assert.Null(Translate(new { title = "x" }));
    }

    [Fact]
    public async Task Forget_me_purges_the_persons_bus_events_only()
    {
        var (person, other, household) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var events = new FakeBusEventRepository();
        void Add(EventScope scope, Guid? userId) => events.Add(BusEvent.Record(
            scope, household, userId, "households", "t", "s", EventVisibility.Member, false, null, Now, Now));
        Add(EventScope.Account, person);
        Add(EventScope.Household, person);
        Add(EventScope.Account, other);
        Add(EventScope.Household, null);
        var handler = new ForgetUserHandler(new FakeRunRepository(), new DecideHandlerTests.NoConversations(), new FakePreApprovedToolStore(), events, new FakeEventWebhookRepository(), new FakeAutomationRepository(), new FixedTime(Now), new NoScopedModels(), new FakeCatalogSampleRepository());

        await handler.Handle(new ForgetUserCommand(person), CancellationToken.None);

        Assert.Equal([other, null], events.Events.Select(e => e.UserId));
    }

    [Fact]
    public async Task Core_messages_become_bus_events_and_notifications_one_per_recipient()
    {
        var sender = new RecordingSender();
        await using var provider = new ServiceCollection()
            .AddSingleton<ISender>(sender)
            .AddSingleton(TimeProvider.System)
            .AddMassTransitTestHarness(bus => bus.AddConsumer<CoreEventsConsumer>())
            .BuildServiceProvider(true);
        var harness = provider.GetRequiredService<ITestHarness>();
        await harness.Start();
        var (household, first, second) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        await harness.Bus.Publish(new NotificationRequested([first, second, first], "chat", "message", "Dom", "tajne", "/x", household));
        await harness.Bus.Publish(new DeviceStateChanged(household, Guid.NewGuid(), "salon", "{}", Now));
        await harness.Bus.Publish(new MemberLeft(household, first, MemberLeftReason.Erased));
        await harness.Bus.Publish(new DeviceEventOccurred(household, Guid.NewGuid(), "salon", "button", "{\"clicks\":1}", Now, true));
        Assert.True(await harness.Consumed.Any<DeviceEventOccurred>());
        Assert.True(await harness.Consumed.Any<NotificationRequested>());
        Assert.True(await harness.Consumed.Any<MemberLeft>());
        await harness.InactivityTask;

        var sent = sender.Sent.Cast<RecordBusEventCommand>().ToList();
        Assert.Equal(3, sent.Count);
        var notifications = sent.Where(c => c.Source == "notifications").ToList();
        Assert.Equal([first, second], notifications.Select(c => c.UserId!.Value));
        Assert.All(notifications, c => Assert.Equal((EventScope.Account, (Guid?)null), (c.Scope, c.HouseholdId)));
        Assert.All(notifications, c => Assert.DoesNotContain("tajne", c.DataJson, StringComparison.Ordinal));
        var button = Assert.Single(sent, c => c.Source == "devices");
        Assert.Equal(("device.event.button", EventVisibility.Member, true), (button.Type, button.Visibility, button.IsLocation));
        Assert.Contains("\"clicks\":1", button.DataJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_add_ons_event_is_recorded_for_its_household_or_account()
    {
        var sender = new RecordingSender();
        await using var provider = new ServiceCollection()
            .AddSingleton<ISender>(sender)
            .AddSingleton(TimeProvider.System)
            .AddMassTransitTestHarness(bus => bus.AddConsumer<CoreEventsConsumer>())
            .BuildServiceProvider(true);
        var harness = provider.GetRequiredService<ITestHarness>();
        await harness.Start();
        var (household, actor, owner) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        await harness.Bus.Publish(new HomeApps.Contracts.HomeMix.AddonEventPublished(Guid.NewGuid(), "echo", "Household", household, actor, "heard", "Coś", null, Now, 2));
        await harness.Bus.Publish(new HomeApps.Contracts.HomeMix.AddonEventPublished(Guid.NewGuid(), "echo", "User", owner, owner, "heard", "Coś", """{"n":1}""", Now));
        await harness.InactivityTask;

        var sent = sender.Sent.Cast<RecordBusEventCommand>().ToList();
        Assert.Equal(2, sent.Count);
        var home = Assert.Single(sent, c => c.Scope == EventScope.Household);
        Assert.Equal(((Guid?)household, (Guid?)actor, "echo", "heard", EventVisibility.Member), (home.HouseholdId, home.UserId, home.Source, home.Type, home.Visibility));
        var account = Assert.Single(sent, c => c.Scope == EventScope.Account);
        Assert.Equal((2, 0), (home.CorrelationDepth, account.CorrelationDepth));
        Assert.Equal(((Guid?)null, (Guid?)owner, EventVisibility.OwnerOnly, """{"n":1}"""), (account.HouseholdId, account.UserId, account.Visibility, account.DataJson));
    }

    [Fact]
    public async Task A_removed_device_and_a_new_invite_become_household_events()
    {
        var sender = new RecordingSender();
        await using var provider = new ServiceCollection()
            .AddSingleton<ISender>(sender)
            .AddSingleton(TimeProvider.System)
            .AddMassTransitTestHarness(bus => bus.AddConsumer<CoreEventsConsumer>())
            .BuildServiceProvider(true);
        var harness = provider.GetRequiredService<ITestHarness>();
        await harness.Start();
        var (household, author) = (Guid.NewGuid(), Guid.NewGuid());

        await harness.Bus.Publish(new DeviceRemoved(household, Guid.NewGuid(), "salon", Now));
        await harness.Bus.Publish(new InviteCreated(household, Guid.NewGuid(), author, HouseholdRole.Guest, Now.AddDays(1), Now));
        Assert.True(await harness.Consumed.Any<DeviceRemoved>());
        Assert.True(await harness.Consumed.Any<InviteCreated>());
        await harness.InactivityTask;

        var sent = sender.Sent.Cast<RecordBusEventCommand>().ToList();
        var removed = Assert.Single(sent, c => c.Type == "device.removed");
        Assert.Equal((EventScope.Household, (Guid?)household, "devices", EventVisibility.Member), (removed.Scope, removed.HouseholdId, removed.Source, removed.Visibility));
        var invite = Assert.Single(sent, c => c.Type == "invite.created");
        Assert.Equal((EventScope.Household, (Guid?)author, "households", EventVisibility.Admin), (invite.Scope, invite.UserId, invite.Source, invite.Visibility));
    }

    [Fact]
    public async Task More_core_messages_become_events_with_their_audience()
    {
        var sender = new RecordingSender();
        await using var provider = new ServiceCollection()
            .AddSingleton<ISender>(sender)
            .AddSingleton(TimeProvider.System)
            .AddMassTransitTestHarness(bus => bus.AddConsumer<CoreEventsConsumer>())
            .BuildServiceProvider(true);
        var harness = provider.GetRequiredService<ITestHarness>();
        await harness.Start();
        var (household, person, heir) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        await harness.Bus.Publish(new DeviceWentSilent(household, Guid.NewGuid(), "salon", Now));
        await harness.Bus.Publish(new HouseholdDevicePaired(Guid.NewGuid(), household, "fotel"));
        await harness.Bus.Publish(new HouseholdUpdated(household, "Dom", null));
        await harness.Bus.Publish(new HouseholdRestored(household));
        await harness.Bus.Publish(new OwnershipTransferred(household, "Dom", person, heir, OwnershipTransferReason.OwnerErased));
        await harness.Bus.Publish(new HomeApps.Contracts.Accounts.UserEnabled(person));
        await harness.Bus.Publish(new HomeApps.Contracts.Auth.IdentitySignedIn(person, Now, HomeApps.Contracts.Auth.SignInMethod.Google, "web"));
        await harness.Bus.Publish(new HomeApps.Contracts.HomeMix.AddonInstallationRemoved(Guid.NewGuid(), "notatki", "Household", household, Now));
        await harness.Bus.Publish(new HomeApps.Contracts.HomeMix.AddonInstallationRemoved(Guid.NewGuid(), "pomodoro", "User", person, Now));
        await harness.InactivityTask;

        var sent = sender.Sent.Cast<RecordBusEventCommand>().ToList();
        Assert.Equal(9, sent.Count);
        Assert.Equal(EventVisibility.Member, Assert.Single(sent, c => c.Type == "device.went_silent").Visibility);
        Assert.Equal(EventVisibility.Admin, Assert.Single(sent, c => c.Type == "device.paired").Visibility);
        Assert.Single(sent, c => c.Type == "household.updated");
        Assert.Single(sent, c => c.Type == "household.restored");
        var heirs = Assert.Single(sent, c => c.Type == "household.ownership_transferred");
        Assert.Equal((Guid?)heir, heirs.UserId);
        Assert.DoesNotContain(person.ToString(), heirs.DataJson, StringComparison.Ordinal);
        Assert.Equal((EventScope.Account, (Guid?)person), sent.Where(c => c.Type == "account.enabled").Select(c => (c.Scope, c.UserId)).Single());
        Assert.Contains("\"method\":\"Google\"", Assert.Single(sent, c => c.Type == "account.signed_in").DataJson, StringComparison.Ordinal);
        var removed = sent.Where(c => c.Type == "addon.removed").ToList();
        Assert.Contains(removed, c => c is { Scope: EventScope.Household, Visibility: EventVisibility.Admin } && c.HouseholdId == household);
        Assert.Contains(removed, c => c is { Scope: EventScope.Account, Visibility: EventVisibility.OwnerOnly } && c.UserId == person);
    }

    [Fact]
    public void A_plugins_message_reads_as_words_in_the_catalog() =>
        Assert.Equal("Task completed", PluginEventTranslation.TitleOf("HomeApps.Todo.Contracts.TaskCompleted"));

    [Fact]
    public async Task A_redelivered_message_is_recorded_and_announced_once()
    {
        var events = new FakeBusEventRepository();
        var bus = new FakeBus();
        var handler = new RecordBusEventHandler(events, bus, new FixedTime(Now));
        var command = new RecordBusEventCommand(
            EventScope.Household, Guid.NewGuid(), null, "notes", "t", "s", EventVisibility.Member, Now, SourceMessageId: Guid.NewGuid());

        await handler.Handle(command, CancellationToken.None);
        await handler.Handle(command, CancellationToken.None);
        await handler.Handle(command with { Source = "todo" }, CancellationToken.None);

        Assert.Equal(["notes", "todo"], events.Events.Select(e => e.Source));
        Assert.Equal(2, bus.Published.Count);
    }

    [Fact]
    public async Task The_announcement_keeps_the_correlation_depth()
    {
        var bus = new FakeBus();
        var handler = new RecordBusEventHandler(new FakeBusEventRepository(), bus, new FixedTime(Now));

        await handler.Handle(
            new RecordBusEventCommand(EventScope.Household, Guid.NewGuid(), null, "echo", "heard", "s", EventVisibility.Member, Now, CorrelationDepth: 2),
            CancellationToken.None);

        Assert.Equal(2, Assert.IsType<HomeApps.Contracts.Events.BusEventRecorded>(Assert.Single(bus.Published)).CorrelationDepth);
    }

    [Fact]
    public async Task A_queue_that_does_not_get_ready_is_stopped_and_tried_again()
    {
        var connector = new FailingConnector();
        await using var provider = new ServiceCollection().BuildServiceProvider();
        using var bridge = new PluginEventsHostedBridge(
            connector,
            new ManifestClients(JsonSerializer.Serialize(new { events = new { publishes = new List<string> { "Notes.NoteAdded" } } })),
            Options.Create(new GatewayOptions { Plugins = "notes" }),
            provider.GetRequiredService<IServiceScopeFactory>(),
            TimeProvider.System,
            NullLogger<PluginEventsHostedBridge>.Instance);

        await bridge.BindAsync(CancellationToken.None);
        await bridge.BindAsync(CancellationToken.None);

        Assert.Equal((2, 2), (connector.Connected, connector.Stopped));
    }

    [Fact]
    public async Task The_bridge_records_a_plugin_message_it_only_knows_by_name()
    {
        var sender = new RecordingSender();
        await using var provider = new ServiceCollection()
            .AddSingleton<ISender>(sender)
            .AddMassTransitTestHarness()
            .BuildServiceProvider(true);
        var harness = provider.GetRequiredService<ITestHarness>();
        await harness.Start();
        var type = typeof(PluginNoteAdded).FullName!;
        using var bridge = new PluginEventsHostedBridge(
            provider.GetRequiredService<IReceiveEndpointConnector>(),
            new ManifestClients(JsonSerializer.Serialize(new { events = new { publishes = new[] { type, "HomeApps.Contracts.Assistant.AssistantInvoked" } } })),
            Options.Create(new GatewayOptions { Plugins = "notes" }),
            provider.GetRequiredService<IServiceScopeFactory>(),
            TimeProvider.System,
            NullLogger<PluginEventsHostedBridge>.Instance);
        await bridge.BindAsync(CancellationToken.None);
        var household = Guid.NewGuid();

        var messageId = Guid.NewGuid();

        await harness.Bus.Publish(new PluginNoteAdded(household, "Zakupy"), context => context.MessageId = messageId);

        for (var i = 0; i < 100 && sender.Sent.IsEmpty; i++)
        {
            await Task.Delay(50);
        }

        var command = Assert.IsType<RecordBusEventCommand>(Assert.Single(sender.Sent));
        Assert.Equal((EventScope.Household, (Guid?)household, "notes", "plugin_note_added"), (command.Scope, command.HouseholdId, command.Source, command.Type));
        Assert.Equal(messageId, command.SourceMessageId);
    }
}
