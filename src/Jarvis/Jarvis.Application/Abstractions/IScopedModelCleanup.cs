namespace Jarvis.Application.Abstractions;

/// <summary>Takes a person's or a household's own model bindings away when the access behind them ends.</summary>
public interface IScopedModelCleanup
{
    /// <summary>"Forget me": the person's own model settings go, households stop using their computer, their connection is evicted.</summary>
    Task ForgetUserAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Households stop using a person's computer: only <paramref name="householdId"/> when given (left, lost the role, archived),
    /// otherwise every household that picked them. <paramref name="userId"/> <c>null</c> means whoever it was (archived).
    /// </summary>
    Task ReleaseDesktopAsync(Guid? householdId, Guid? userId, CancellationToken cancellationToken);
}
