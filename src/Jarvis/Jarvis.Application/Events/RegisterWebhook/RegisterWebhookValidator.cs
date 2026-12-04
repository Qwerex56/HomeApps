using FluentValidation;
using Jarvis.Domain.Events;

namespace Jarvis.Application.Events.RegisterWebhook;

internal sealed class RegisterWebhookValidator : AbstractValidator<RegisterWebhookCommand>
{
    public RegisterWebhookValidator()
    {
        RuleFor(c => c.Secret).MinimumLength(16).MaximumLength(EventWebhook.MaxSecretLength).When(c => c.Secret is not null);
        RuleFor(c => c.EventTypes).Must(t => t!.Count <= EventWebhook.MaxEventTypes
                && t.All(x => !string.IsNullOrWhiteSpace(x) && x.Length <= BusEvent.MaxTypeLength))
            .When(c => c.EventTypes is not null);
    }
}
