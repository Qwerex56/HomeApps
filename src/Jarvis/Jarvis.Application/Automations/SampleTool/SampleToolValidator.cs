using FluentValidation;
using Jarvis.Domain.Automations;

namespace Jarvis.Application.Automations.SampleTool;

internal sealed class SampleToolValidator : AbstractValidator<SampleToolCommand>
{
    public SampleToolValidator()
    {
        RuleFor(c => c.Tool).NotEmpty().MaximumLength(CatalogSample.MaxToolLength);
        RuleFor(c => c.Args).Must(a => a is null || a.Value.ValueKind is System.Text.Json.JsonValueKind.Object or System.Text.Json.JsonValueKind.Null);
    }
}
