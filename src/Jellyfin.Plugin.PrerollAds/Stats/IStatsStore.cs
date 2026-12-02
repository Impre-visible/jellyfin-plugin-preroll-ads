namespace Jellyfin.Plugin.PrerollAds.Stats;

/// <summary>
/// Aggregated daily ad stats. Never stores user ids.
/// </summary>
public interface IStatsStore
{
    /// <summary>Counts an event.</summary>
    /// <param name="day">The day (server UTC).</param>
    /// <param name="type">The event.</param>
    /// <param name="tagId">The tag, if any; must be a known tag id.</param>
    /// <param name="reason">Why it failed, for <see cref="AdEventType.Error"/>.</param>
    void Record(DateOnly day, AdEventType type, string? tagId, AdErrorReason? reason = null);

    /// <summary>Records how many users have ads turned off.</summary>
    /// <param name="day">The day.</param>
    /// <param name="count">The count.</param>
    void SetOptedOutUsers(DateOnly day, int count);

    /// <summary>Gets the stats of the last days, oldest first, one entry per day.</summary>
    /// <param name="today">Today.</param>
    /// <param name="days">How many days.</param>
    /// <returns>The days.</returns>
    IReadOnlyList<KeyValuePair<DateOnly, DailyStats>> GetRange(DateOnly today, int days);
}
