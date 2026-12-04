using Auth.Domain.ConnectedApps;
using FluentValidation;

namespace Auth.Application.ConnectedApps.DecideConsent;

internal sealed class DecideConsentValidator : AbstractValidator<DecideConsentCommand>
{
    public DecideConsentValidator()
    {
        RuleFor(c => c.Request).NotNull();
        RuleFor(c => c.Request.State).MaximumLength(1000);

        // household-events 2.13: a webhook goes to one host the person saw and approved.
        When(c => c.Allow && c.Events is not null, () =>
        {
            RuleFor(c => c.Events!.HouseholdIds).Must(ids => ids.Count <= EventGrant.MaxHouseholds);
            RuleFor(c => c.Events!.WebhookHost)
                .NotEmpty()
                .MaximumLength(EventGrant.WebhookHostMaxLength)
                .Must(host => Uri.CheckHostName(host) != UriHostNameType.Unknown)
                .When(c => c.Events!.Webhook);
        });
    }
}
