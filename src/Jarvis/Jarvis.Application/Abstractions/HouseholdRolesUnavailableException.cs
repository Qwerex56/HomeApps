namespace Jarvis.Application.Abstractions;

/// <summary>Households did not say who is in a household; nothing of it is shown until it does.</summary>
public sealed class HouseholdRolesUnavailableException : Exception
{
    public HouseholdRolesUnavailableException() : base("Households did not answer.")
    {
    }

    public HouseholdRolesUnavailableException(string message) : base(message)
    {
    }

    public HouseholdRolesUnavailableException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
