namespace Jarvis.Domain.Automations;

/// <summary>automations 2.16, 2.17: the settings of an "Ask Jarvis" block.</summary>
/// <param name="AllowedTools">Tools that change something and the author chose; reading needs no choice. Choosing is the consent.</param>
/// <param name="ResponseSchema">The fields the answer must have: name to <c>string</c>, <c>number</c> or <c>boolean</c>.</param>
public sealed record FlowJarvis(
    string Prompt, IReadOnlyList<string>? AllowedTools = null, IReadOnlyDictionary<string, string>? ResponseSchema = null)
{
    public const int MaxPromptLength = 4000;
    public const int MaxTools = 20;
    public const int MaxFields = 10;
    public const int MaxFieldLength = 40;

    /// <summary>The gateway's tool that starts automations: never one a block of an automation may use (2.41).</summary>
    public const string RunTool = "automations_run";

    public IReadOnlyList<string> Tools => AllowedTools ?? [];
}
