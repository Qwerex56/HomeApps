namespace Jarvis.Domain.Settings;

/// <summary>The computer's owner decides whether the household may use it as its model (jarvis-model-per-scope 2.13).</summary>
public enum DesktopConsentStatus
{
    None,
    Pending,
    Approved,
    Revoked,
}
