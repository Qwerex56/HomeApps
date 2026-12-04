using FluentValidation;
using Jarvis.Domain.Automations;

namespace Jarvis.Application.Automations.SaveAutomation;

internal sealed class SaveAutomationValidator : AbstractValidator<SaveAutomationCommand>
{
    public SaveAutomationValidator()
    {
        RuleFor(c => c.Name).NotEmpty().MaximumLength(Automation.MaxNameLength);
        RuleFor(c => c.Trigger).NotNull();
        RuleFor(c => c.Actions).NotEmpty();
    }
}
