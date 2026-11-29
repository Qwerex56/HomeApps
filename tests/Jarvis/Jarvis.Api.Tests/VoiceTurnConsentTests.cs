using Jarvis.Application.Voice;

namespace Jarvis.Api.Tests;

/// <summary>"Tak, nie pytaj więcej" confirms and remembers; a plain "tak" or "nie" does not remember (spec 2.13).</summary>
public sealed class VoiceTurnConsentTests
{
    [Theory]
    [InlineData("tak, nie pytaj więcej")]
    [InlineData("Tak, nie pytaj więcej!")]
    [InlineData("zawsze tak")]
    [InlineData("zrób i nie pytaj")]
    [InlineData("tak, nie pytaj")]
    public void A_remember_phrase_confirms_and_remembers(string said) =>
        Assert.Equal(new ConsentResult(true, true), Consent.Evaluate(said));

    [Theory]
    [InlineData("nie pytaj więcej")]
    [InlineData("nie, nie pytaj więcej")]
    [InlineData("nie pytaj więcej, anuluj")]
    [InlineData("anuluj, zawsze tak")]
    public void A_refusal_or_bare_phrase_never_approves(string said) =>
        Assert.NotEqual(true, Consent.Evaluate(said).Approved);

    [Theory]
    [InlineData("tak", true)]
    [InlineData("nie", false)]
    [InlineData("nie wiem, co kupić", null)]
    [InlineData("", null)]
    public void A_plain_answer_never_remembers(string said, bool? approved) =>
        Assert.Equal(new ConsentResult(approved, false), Consent.Evaluate(said));
}
