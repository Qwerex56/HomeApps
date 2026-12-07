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

    public static Error Forbidden => new AppError(
        "jarvis.forbidden", "You may not change this model connection.", ErrorKind.Forbidden);

    public static Error HouseholdNotFound => new AppError(
        "jarvis.household_not_found", "The household was not found.", ErrorKind.NotFound);

    public static Error KeyRequired => new AppError(
        "jarvis.llm_key_required", "The address points to another host: enter the API key again, the stored one is not sent there.", ErrorKind.Validation);

    public static Error InvalidUrl => new AppError(
        "jarvis.llm_url", "The model URL must be an http or https address.", ErrorKind.Validation);

    public static Error InvalidModel => new AppError(
        "jarvis.llm_model", "The model name is required.", ErrorKind.Validation);

    public static Error TooLong => new AppError(
        "jarvis.llm_length", "The URL, the model name or the key is too long.", ErrorKind.Validation);

    public static Error InvalidMode => new AppError(
        "jarvis.llm_mode", "The model mode is not known.", ErrorKind.Validation);
}
