using FluentValidation;

namespace Jarvis.Application.Automations.DryRun;

internal sealed class DryRunValidator : AbstractValidator<DryRunCommand>
{
    public DryRunValidator()
    {
        RuleFor(c => c.Scope).NotEmpty().MaximumLength(16);
        RuleFor(c => c.Graph).NotNull();
    }
}
