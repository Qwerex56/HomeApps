using System.Security.Cryptography;
using System.Text;
using FluentResults;
using HomeApps.BuildingBlocks.Application.Messaging;
using Jarvis.Application.Abstractions;
using Jarvis.Domain.Events;

namespace Jarvis.Application.Events.RegisterWebhook;

internal sealed class RegisterWebhookHandler(
    IEventWebhookRepository webhooks, ISsrfGuard guard, IWebhookSecrets secrets, IHouseholdRoles roles, TimeProvider time)
    : ICommandHandler<RegisterWebhookCommand, WebhookView>
{
    public async Task<Result<WebhookView>> Handle(RegisterWebhookCommand command, CancellationToken cancellationToken)
    {
        if (command.Url is not { Length: > 0 and <= EventWebhook.MaxUrlLength }
            || !Uri.TryCreate(command.Url, UriKind.Absolute, out var url)
            || !guard.Allows(url))
        {
            return Result.Fail<WebhookView>(EventErrors.InvalidWebhookUrl);
        }

        if (!string.Equals(url.IdnHost, command.ApprovedHost, StringComparison.OrdinalIgnoreCase))
        {
            return Result.Fail<WebhookView>(EventErrors.WebhookHostMismatch);
        }

        EventScope scope;
        switch (command.Scope?.ToUpperInvariant())
        {
            case "ACCOUNT" when command.HouseholdId is null:
                scope = EventScope.Account;
                break;
            case "HOUSEHOLD" when command.HouseholdId is not null:
                scope = EventScope.Household;
                break;
            default:
                return Result.Fail<WebhookView>(EventErrors.InvalidQuery);
        }

        if (!command.Grant.Allows(scope == EventScope.Account, command.HouseholdId, isLocation: false))
        {
            return Result.Fail<WebhookView>(EventErrors.ConsentRequired);
        }

        if (command.HouseholdId is { } household && await roles.GetRoleAsync(household, command.UserId, cancellationToken) is null)
        {
            return Result.Fail<WebhookView>(EventErrors.HouseholdNotFound);
        }

        if ((await webhooks.ListAsync(command.UserId, command.Grant.SessionId, cancellationToken)).Count(w => w.Enabled) >= EventWebhook.MaxPerApp)
        {
            return Result.Fail<WebhookView>(EventErrors.WebhookLimit);
        }

        var secret = command.Secret ?? Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        var webhook = EventWebhook.Register(
            command.UserId, command.Grant.SessionId, command.ClientId, command.Url,
            Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(secret))), secrets.Protect(secret), scope,
            command.HouseholdId, command.Grant.Location, command.EventTypes ?? [], time.GetUtcNow());
        webhooks.Add(webhook);
        return WebhookView.Of(webhook, command.Secret is null ? secret : null);
    }
}
