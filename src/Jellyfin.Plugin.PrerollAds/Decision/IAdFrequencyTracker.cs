using System.Collections.Concurrent;

namespace Jellyfin.Plugin.PrerollAds.Decision;

/// <summary>
/// Remembers when each user last saw an ad start. In memory only: resets on server restart.
/// </summary>
public interface IAdFrequencyTracker
{
    /// <summary>Gets when the user last saw an ad start.</summary>
    /// <param name="userId">The user id.</param>
    /// <returns>The time or null.</returns>
    DateTimeOffset? GetLastAdShown(Guid userId);

    /// <summary>Records that an ad started for the user.</summary>
    /// <param name="userId">The user id.</param>
    /// <param name="at">When.</param>
    void RecordAdShown(Guid userId, DateTimeOffset at);
}

/// <inheritdoc />
public sealed class InMemoryAdFrequencyTracker : IAdFrequencyTracker
{
    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _lastShown = new();

    /// <inheritdoc />
    public DateTimeOffset? GetLastAdShown(Guid userId) =>
        _lastShown.TryGetValue(userId, out var at) ? at : null;

    /// <inheritdoc />
    public void RecordAdShown(Guid userId, DateTimeOffset at) => _lastShown[userId] = at;
}
