namespace Jarvis.Domain.Automations;

/// <summary>JARVIS's copy of an account's IANA time zone, from <c>UserProfileUpdated</c>, for the hours of account automations (2.21).</summary>
public sealed class AccountTimeZone
{
    public const int MaxLength = 64;

    /// <summary>For an account whose zone JARVIS has not heard of; the same as Accounts' and Households' own default.</summary>
    public const string Fallback = "Europe/Warsaw";

    private AccountTimeZone() { }

    public Guid UserId { get; private set; }

    public string TimeZone { get; private set; } = Fallback;

    public static AccountTimeZone Of(Guid userId, string timeZone) => new() { UserId = userId, TimeZone = timeZone };

    public void Change(string timeZone) => TimeZone = timeZone;
}
