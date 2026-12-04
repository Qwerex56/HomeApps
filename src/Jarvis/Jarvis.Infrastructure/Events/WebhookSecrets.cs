using Jarvis.Application.Abstractions;
using Microsoft.AspNetCore.DataProtection;

namespace Jarvis.Infrastructure.Events;

internal sealed class WebhookSecrets(IDataProtectionProvider provider) : IWebhookSecrets
{
    private readonly IDataProtector _protector = provider.CreateProtector("homeapps-jarvis.event-webhooks");

    public string Protect(string secret) => _protector.Protect(secret);

    public string Unprotect(string encrypted) => _protector.Unprotect(encrypted);
}
