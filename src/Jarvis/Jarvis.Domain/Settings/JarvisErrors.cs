using FluentResults;
using HomeApps.BuildingBlocks.Domain.Errors;

namespace Jarvis.Domain.Settings;

public static class JarvisErrors
{
    public static Error ScopedModelsDisabled => new AppError(
        "jarvis.scoped_models_disabled", "Owner serwera wyłączył własne modele.", ErrorKind.Forbidden);

    public static Error SsrfBlocked => new AppError(
        "jarvis.llm_ssrf_blocked", "Ten adres jest niedostępny dla modeli domu i konta.", ErrorKind.Validation);

    public static Error DesktopMemberInvalid => new AppError(
        "jarvis.llm_desktop_member_invalid", "The chosen person is not a member of the household.", ErrorKind.Validation);

    public static Error ConsentNotFound => new AppError(
        "jarvis.consent_not_found", "There is no pending or active request to use this computer.", ErrorKind.NotFound);

    public static Error InvalidTimeout => new AppError(
        "jarvis.llm_timeout", "The timeout must be between 1 and 120 seconds.", ErrorKind.Validation);
}
