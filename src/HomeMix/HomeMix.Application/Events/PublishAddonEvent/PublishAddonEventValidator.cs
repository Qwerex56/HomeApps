using System.Text.Json;
using FluentValidation;

namespace HomeMix.Application.Events.PublishAddonEvent;

internal sealed class PublishAddonEventValidator : AbstractValidator<PublishAddonEventCommand>
{
    /// <summary>What the bus keeps of an event's data.</summary>
    public const int MaxDataLength = 8192;

    public PublishAddonEventValidator()
    {
        RuleFor(c => c.Type).NotEmpty().MaximumLength(64);
        RuleFor(c => c.Summary).NotEmpty().MaximumLength(256);
        RuleFor(c => c.Data)
            .Must(d => d is null || d.Value.ValueKind == JsonValueKind.Null
                || (d.Value.ValueKind == JsonValueKind.Object && d.Value.GetRawText().Length <= MaxDataLength))
            .WithMessage($"data must be an object of at most {MaxDataLength} characters.");
    }
}
