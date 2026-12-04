namespace Jarvis.Domain.Events;

/// <summary>household-events 2.3: the lowest role that may see an event; <see cref="OwnerOnly"/> is the account's owner alone.</summary>
public enum EventVisibility
{
    Guest = 0,
    Member = 1,
    Admin = 2,
    OwnerOnly = 3,
}
