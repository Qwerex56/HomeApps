namespace Jarvis.Application.Abstractions;

/// <summary>Webhook signing secrets are kept encrypted.</summary>
public interface IWebhookSecrets
{
    string Protect(string secret);

    string Unprotect(string encrypted);
}
