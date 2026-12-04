using Jarvis.Application.Automations;
using System.Text.Json;
using FluentResults;
using HomeApps.Contracts.Accounts;
using HomeApps.Contracts.Auth;
using HomeApps.Contracts.Devices;
using HomeApps.Contracts.HomeMix;
using HomeApps.Contracts.Households;
using HomeApps.Contracts.Notifications;
using Jarvis.Application.Events.RecordBusEvent;
using Jarvis.Domain.Events;
using MassTransit;
using MediatR;

namespace Jarvis.Infrastructure.Events;

/// <summary>
/// household-events 2.6, 2.7, 2.12: the messages the core already sends become bus events; their senders and other
/// consumers are unchanged. Device state is never recorded (2.5), and "forget me" only removes (<c>UserErasedConsumer</c>).
/// </summary>
public sealed class CoreEventsConsumer(ISender sender, TimeProvider time) :
    IConsumer<DeviceEventOccurred>,
    IConsumer<DeviceRemoved>,
    IConsumer<DeviceWentSilent>,
    IConsumer<HouseholdDevicePaired>,
    IConsumer<InviteCreated>,
    IConsumer<MemberJoined>,
    IConsumer<MemberLeft>,
    IConsumer<MemberRoleChanged>,
    IConsumer<HouseholdArchived>,
    IConsumer<HouseholdRestored>,
    IConsumer<HouseholdUpdated>,
    IConsumer<OwnershipTransferred>,
    IConsumer<UserProfileUpdated>,
    IConsumer<UserDisabled>,
    IConsumer<UserEnabled>,
    IConsumer<IdentitySignedIn>,
    IConsumer<AddonInstallationRemoved>,
    IConsumer<NotificationRequested>,
    IConsumer<AddonEventPublished>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Task Consume(ConsumeContext<DeviceEventOccurred> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var m = context.Message;
        return SendAsync(context, new RecordBusEventCommand(
            EventScope.Household, m.HouseholdId, null, "devices", $"device.event.{m.Name}",
            $"{m.Device?.Name ?? m.Slug}: {m.Name}", EventVisibility.Member, m.OccurredAt,
            DeviceData(m), m.IsLocation));
    }

    public Task Consume(ConsumeContext<DeviceRemoved> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var m = context.Message;
        return SendAsync(context, new RecordBusEventCommand(
            EventScope.Household, m.HouseholdId, null, "devices", "device.removed", $"Usunięto urządzenie: {m.Name}",
            EventVisibility.Member, m.RemovedAt, JsonSerializer.Serialize(new { deviceId = m.DeviceId }, Json)));
    }

    public Task Consume(ConsumeContext<DeviceWentSilent> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var m = context.Message;
        return SendAsync(context, new RecordBusEventCommand(
            EventScope.Household, m.HouseholdId, null, "devices", "device.went_silent", $"Urządzenie milczy: {m.Name}",
            EventVisibility.Member, At(context), JsonSerializer.Serialize(new { deviceId = m.DeviceId, lastStatusAt = m.LastStatusAt }, Json)));
    }

    public Task Consume(ConsumeContext<HouseholdDevicePaired> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var m = context.Message;
        return SendAsync(context, new RecordBusEventCommand(
            EventScope.Household, m.HouseholdId, null, "devices", "device.paired", $"Sparowano urządzenie: {m.Name}",
            EventVisibility.Admin, At(context), JsonSerializer.Serialize(new { deviceId = m.DeviceId }, Json)));
    }

    /// <summary>The author is the subject, so "forget me" finds it; no code, link or email is in the message.</summary>
    public Task Consume(ConsumeContext<InviteCreated> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var m = context.Message;
        return SendAsync(context, new RecordBusEventCommand(
            EventScope.Household, m.HouseholdId, m.CreatedBy, "households", "invite.created", "Utworzono zaproszenie do domu",
            EventVisibility.Admin, m.CreatedAt,
            JsonSerializer.Serialize(new { inviteId = m.InviteId, role = m.Role.ToString(), expiresAt = m.ExpiresAt }, Json)));
    }

    public Task Consume(ConsumeContext<MemberJoined> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var m = context.Message;
        return SendAsync(context, Member(context, m.HouseholdId, m.UserId, "member.joined", "Ktoś dołączył do domu",
            EventVisibility.Member, new { userId = m.UserId, role = m.Role.ToString() }));
    }

    public Task Consume(ConsumeContext<MemberLeft> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var m = context.Message;

        // It may arrive after UserErased has purged the person: recording it would bring them back.
        return m.Reason == MemberLeftReason.Erased
            ? Task.CompletedTask
            : SendAsync(context, Member(context, m.HouseholdId, m.UserId, "member.left", "Ktoś opuścił dom",
                EventVisibility.Member, new { userId = m.UserId, reason = m.Reason.ToString() }));
    }

    public Task Consume(ConsumeContext<MemberRoleChanged> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var m = context.Message;
        return SendAsync(context, Member(context, m.HouseholdId, m.UserId, "member.role_changed", "Zmieniono rolę domownika",
            EventVisibility.Admin, new { userId = m.UserId, oldRole = m.OldRole.ToString(), newRole = m.NewRole.ToString() }));
    }

    public Task Consume(ConsumeContext<HouseholdArchived> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return SendAsync(context, new RecordBusEventCommand(
            EventScope.Household, context.Message.HouseholdId, null, "households", "household.archived",
            "Dom zarchiwizowano", EventVisibility.Member, At(context)));
    }

    public Task Consume(ConsumeContext<HouseholdRestored> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return SendAsync(context, new RecordBusEventCommand(
            EventScope.Household, context.Message.HouseholdId, null, "households", "household.restored",
            "Dom przywrócono", EventVisibility.Member, At(context)));
    }

    /// <summary>The name and description stay with Households; the receiver reads them with its own rights.</summary>
    public Task Consume(ConsumeContext<HouseholdUpdated> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return SendAsync(context, new RecordBusEventCommand(
            EventScope.Household, context.Message.HouseholdId, null, "households", "household.updated",
            "Zmieniono dane domu", EventVisibility.Member, At(context)));
    }

    /// <summary>The new owner is the subject, so "forget me" finds it; an erased owner's id is not kept.</summary>
    public Task Consume(ConsumeContext<OwnershipTransferred> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var m = context.Message;
        if (m.Reason == OwnershipTransferReason.OwnerErased)
        {
            return SendAsync(context, Member(context, m.HouseholdId, m.ToUserId, "household.ownership_transferred", "Dom ma nowego właściciela",
                EventVisibility.Member, new { toUserId = m.ToUserId, reason = m.Reason.ToString() }));
        }

        return SendAsync(context, Member(context, m.HouseholdId, m.ToUserId, "household.ownership_transferred", "Dom ma nowego właściciela",
            EventVisibility.Member, new { fromUserId = m.FromUserId, toUserId = m.ToUserId, reason = m.Reason.ToString() }));
    }

    public Task Consume(ConsumeContext<UserProfileUpdated> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return SendAsync(context, Account(context.Message.UserId, "accounts", "account.profile_updated", "Zmieniono profil konta", At(context)));
    }

    public Task Consume(ConsumeContext<UserDisabled> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return SendAsync(context, Account(context.Message.UserId, "accounts", "account.disabled", "Konto wyłączono", At(context)));
    }

    public Task Consume(ConsumeContext<UserEnabled> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return SendAsync(context, Account(context.Message.UserId, "accounts", "account.enabled", "Konto włączono", At(context)));
    }

    /// <summary>Only how and from which app: no address or device ever reaches the bus.</summary>
    public Task Consume(ConsumeContext<IdentitySignedIn> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var m = context.Message;
        return SendAsync(context, Account(m.UserId, "accounts", "account.signed_in", "Zalogowano się na konto", m.At) with
        {
            DataJson = JsonSerializer.Serialize(new { method = m.Method.ToString(), clientApp = m.ClientApp }, Json),
        });
    }

    /// <summary>A household's admins see an add-on leave; an account's owner sees their own.</summary>
    public Task Consume(ConsumeContext<AddonInstallationRemoved> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var m = context.Message;
        var household = m.TargetKind == "Household";
        return SendAsync(context, new RecordBusEventCommand(
            household ? EventScope.Household : EventScope.Account, household ? m.TargetId : null, household ? null : m.TargetId,
            "homemix", "addon.removed", $"Odinstalowano dodatek: {m.AddonId}", household ? EventVisibility.Admin : EventVisibility.OwnerOnly,
            m.RemovedAt, JsonSerializer.Serialize(new { installationId = m.InstallationId, addonId = m.AddonId }, Json)));
    }

    /// <summary>D6: one account event per recipient, so nobody learns of another's notification.</summary>
    public async Task Consume(ConsumeContext<NotificationRequested> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var m = context.Message;
        var data = JsonSerializer.Serialize(new { source = m.Source, category = m.Category, url = m.Url, householdId = m.HouseholdId }, Json);
        var (automation, depth) = AutomationTag.Read(m.Source, m.Tag);
        foreach (var userId in m.UserIds.Distinct())
        {
            await SendAsync(context, Account(userId, "notifications", "notification.requested", m.Title, At(context)) with
            {
                DataJson = data, CorrelationAutomationId = automation, CorrelationDepth = depth,
            });
        }
    }

    /// <summary>
    /// household-events 2.2, 2.8: a household's add-on speaks to its members, an account's to its owner. The actor of a
    /// household event is its subject, so "forget me" finds it.
    /// </summary>
    public Task Consume(ConsumeContext<AddonEventPublished> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var m = context.Message;
        var household = m.TargetKind == "Household";
        return SendAsync(context, new RecordBusEventCommand(
            household ? EventScope.Household : EventScope.Account, household ? m.TargetId : null, household ? m.ActorUserId : m.TargetId,
            m.AddonId, m.Type, m.Summary, household ? EventVisibility.Member : EventVisibility.OwnerOnly, m.OccurredAt, m.DataJson, CorrelationDepth: m.CorrelationDepth));
    }

    private RecordBusEventCommand Member(
        ConsumeContext context, Guid householdId, Guid userId, string type, string summary, EventVisibility visibility, object data) =>
        new(EventScope.Household, householdId, userId, "households", type, summary, visibility, At(context), JsonSerializer.Serialize(data, Json));

    private static RecordBusEventCommand Account(Guid userId, string source, string type, string summary, DateTimeOffset at) =>
        new(EventScope.Account, null, userId, source, type, summary, EventVisibility.OwnerOnly, at);

    /// <summary>The event's own fields, plus which device said it.</summary>
    private static string DeviceData(DeviceEventOccurred m)
    {
        JsonElement? payload = null;
        if (!string.IsNullOrWhiteSpace(m.Payload))
        {
            try
            {
                using var document = JsonDocument.Parse(m.Payload);
                payload = document.RootElement.Clone();
            }
            catch (JsonException)
            {
                // The event stands without data that cannot be read.
            }
        }

        var data = new Dictionary<string, object?>();
        if (payload is { ValueKind: JsonValueKind.Object } fields)
        {
            foreach (var field in fields.EnumerateObject())
            {
                data[field.Name] = field.Value;
            }
        }
        else if (payload is { } value)
        {
            data["value"] = value;
        }

        data["deviceId"] = m.DeviceId;
        return JsonSerializer.Serialize(data, Json);
    }

    private DateTimeOffset At(ConsumeContext context) =>
        context.SentTime is { } sent ? new DateTimeOffset(DateTime.SpecifyKind(sent, DateTimeKind.Utc)) : time.GetUtcNow();

    private Task<Result> SendAsync(ConsumeContext context, RecordBusEventCommand command) => sender.Send(command, context.CancellationToken);
}
