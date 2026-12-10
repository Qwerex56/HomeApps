using HomeApps.Contracts.Assistant;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Actions.Decide;
using Jarvis.Application.Common;
using Jarvis.Domain.Runs;
using Jarvis.Domain.ToolCalls;

namespace Jarvis.Api.Tests;

/// <summary>A decision tells the channel of the run, and a card keeps its id whatever its status.</summary>
public sealed class DecideHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeRunRepository _runs = new();
    private readonly FakeToolCallRepository _calls = new();
    private readonly FakeBus _bus = new();
    private readonly FakePreApprovedToolStore _store = new();
    private readonly Clock _time = new(Now);
    private readonly Guid _person = Guid.NewGuid();

    [Theory]
    [InlineData(ToolCallStatus.Done)]
    [InlineData(ToolCallStatus.Failed)]
    [InlineData(ToolCallStatus.Denied)]
    [InlineData(ToolCallStatus.NeedsConfirmation)]
    public void Cards_keep_the_confirmation_id_for_every_status(ToolCallStatus status)
    {
        var id = Guid.NewGuid();

        var action = Cards.Action(new ActionView(id, "tool", "text", status, null));

        Assert.Equal(id, action.ConfirmationId);
        Assert.Equal(status.ToString(), action.Status);
    }

    [Fact]
    public async Task A_direct_decision_publishes_the_card_to_the_channel_of_the_run()
    {
        var run = AssistantRun.Start(_person, "chat", "c1/m2", null, "q", _time);
        _runs.Add(run);
        var call = ToolCall.AwaitConfirmation(run.Id, _person, "tool", "{}", _time);
        _calls.Add(call);

        var result = await new DecideHandler(_calls, _runs, new Executor(), _store, _bus, _time)
            .Handle(new DecideCommand(_person, call.Id, true), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var published = Assert.IsType<AssistantResponded>(Assert.Single(_bus.Published));
        Assert.Equal("chat", published.Channel);
        Assert.Equal("c1/m2", published.Reference);
        var action = Assert.Single(published.Actions);
        Assert.Equal(call.Id, action.ConfirmationId);
        Assert.Equal("Done", action.Status);
    }

    [Fact]
    public async Task A_denial_publishes_the_denied_card_to_the_channel_too()
    {
        var run = AssistantRun.Start(_person, "chat", "c1/m3", null, "q", _time);
        _runs.Add(run);
        var call = ToolCall.AwaitConfirmation(run.Id, _person, "tool", "{}", _time);
        _calls.Add(call);

        var result = await new DecideHandler(_calls, _runs, new Executor(), _store, _bus, _time)
            .Handle(new DecideCommand(_person, call.Id, false), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var published = Assert.IsType<AssistantResponded>(Assert.Single(_bus.Published));
        Assert.Equal("chat", published.Channel);
        Assert.Equal("c1/m3", published.Reference);
        var action = Assert.Single(published.Actions);
        Assert.Equal(call.Id, action.ConfirmationId);
        Assert.Equal("Denied", action.Status);
    }

    [Fact]
    public async Task A_run_without_a_reference_publishes_nothing()
    {
        var run = AssistantRun.Start(_person, "app", null, null, "q", _time);
        _runs.Add(run);
        var call = ToolCall.AwaitConfirmation(run.Id, _person, "tool", "{}", _time);
        _calls.Add(call);

        await new DecideHandler(_calls, _runs, new Executor(), _store, _bus, _time)
            .Handle(new DecideCommand(_person, call.Id, false), CancellationToken.None);

        Assert.Empty(_bus.Published);
    }

    [Theory]
    [InlineData(true, true, 1)]
    [InlineData(true, false, 0)]
    [InlineData(false, true, 0)]
    public async Task Only_an_approval_with_remember_keeps_the_tool(bool approve, bool remember, int kept)
    {
        var call = ToolCall.AwaitConfirmation(Guid.NewGuid(), _person, "devboard_entry_move", "{}", _time);
        _calls.Add(call);

        var result = await new DecideHandler(_calls, _runs, new Executor(), _store, _bus, _time)
            .Handle(new DecideCommand(_person, call.Id, approve, remember), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(kept, _store.Items.Count(x => x.UserId == _person && x.ToolName == "devboard_entry_move"));
    }

    [Fact]
    public async Task Forgetting_a_user_drops_their_remembered_tools_only()
    {
        var other = Guid.NewGuid();
        await _store.AddAsync(_person, "a", CancellationToken.None);
        await _store.AddAsync(other, "a", CancellationToken.None);

        await new Jarvis.Application.Accounts.ForgetUser.ForgetUserHandler(_runs, new NoConversations(), _store, new FakeBusEventRepository(), new FakeEventWebhookRepository(), new FakeAutomationRepository(), TimeProvider.System, new NoScopedModels(), new FakeCatalogSampleRepository())
            .Handle(new Jarvis.Application.Accounts.ForgetUser.ForgetUserCommand(_person), CancellationToken.None);

        Assert.Equal(other, Assert.Single(_store.Items).UserId);
    }

    internal sealed class NoConversations : IConversationRepository
    {
        public Task<Jarvis.Domain.Conversations.Conversation?> FindAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult<Jarvis.Domain.Conversations.Conversation?>(null);

        public Task<IReadOnlyList<Jarvis.Domain.Conversations.Conversation>> ListForOwnerAsync(Guid ownerId, string? search, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<Jarvis.Domain.Conversations.Conversation>>([]);

        public Task<IReadOnlyList<Jarvis.Domain.Conversations.ConversationMessage>> MessagesAsync(Guid conversationId, int count, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<Jarvis.Domain.Conversations.ConversationMessage>>([]);

        public void Add(Jarvis.Domain.Conversations.Conversation conversation)
        {
        }

        public void Add(Jarvis.Domain.Conversations.ConversationMessage message)
        {
        }

        public void Remove(Jarvis.Domain.Conversations.Conversation conversation)
        {
        }

        public Task ForgetAsync(Guid ownerId, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task ForgetSatelliteMessagesAsync(DateTimeOffset before, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class Executor : IToolExecutor
    {
        public Task<ToolOutcome> CallAsync(Guid userId, string tool, string? arguments, CancellationToken cancellationToken) =>
            Task.FromResult(new ToolOutcome("ok", false));
    }

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
