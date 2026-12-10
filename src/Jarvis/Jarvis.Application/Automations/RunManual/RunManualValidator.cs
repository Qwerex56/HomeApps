using FluentValidation;

namespace Jarvis.Application.Automations.RunManual;

internal sealed class RunManualValidator : AbstractValidator<RunManualCommand>
{
    public RunManualValidator()
    {
        RuleFor(c => c.AutomationId).NotEmpty();
        RuleFor(c => c.Via).NotEmpty().MaximumLength(16);
    }
}
