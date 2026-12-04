using FluentValidation;
using Jarvis.Domain.Automations;

namespace Jarvis.Application.Automations.DecideApproval;

internal sealed class DecideApprovalValidator : AbstractValidator<DecideApprovalCommand>
{
    public DecideApprovalValidator() => RuleFor(c => c.Reason).MaximumLength(Automation.MaxReasonLength);
}
