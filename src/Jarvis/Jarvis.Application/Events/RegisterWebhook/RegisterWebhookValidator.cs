using System.Text;
using FluentValidation;
using Jarvis.Domain.Events;

namespace Jarvis.Application.Events.RegisterWebhook;

internal sealed class RegisterWebhookValidator : AbstractValidator<RegisterWebhookCommand>
{
    public RegisterWebhookValidator()
    {
        // Bytes, not characters: what is encrypted has to fit its column.
        RuleFor(c => c.Secret)
            .MinimumLength(16)
            .Must(secret => Encoding.UTF8.GetByteCount(secret!) <= EventWebhook.MaxSecretLength)
            .When(c => c.Secret is not null);
        RuleFor(c => c.EventTypes).Must(t => t!.Count <= EventWebhook.MaxEventTypes
                && t.All(x => !string.IsNullOrWhiteSpace(x) && x.Length <= BusEvent.MaxTypeLength))
            .When(c => c.EventTypes is not null);
    }
}
