namespace Jellyfin.Plugin.PrerollAds.Stats;

/// <summary>
/// Counters, with no personal data.
/// </summary>
public class AdCounters
{
    public int Impressions { get; set; }

    public int Completes { get; set; }

    public int Skips { get; set; }

    public int Errors { get; set; }

    internal void Increment(AdEventType type)
    {
        switch (type)
        {
            case AdEventType.Impression: Impressions++; break;
            case AdEventType.Complete: Completes++; break;
            case AdEventType.Skip: Skips++; break;
            case AdEventType.Error: Errors++; break;
            default: break;
        }
    }
}

/// <summary>
/// One day of stats.
/// </summary>
public class DailyStats : AdCounters
{
    /// <summary>Gets or sets the number of times no ad started before the timeout.</summary>
    public int Timeouts { get; set; }

    /// <summary>Gets or sets the number of clicks on "Don't show ads anymore".</summary>
    public int OverlayOptOuts { get; set; }

    /// <summary>Gets or sets the number of users who turned ads off, as last known that day.</summary>
    public int? OptedOutUsers { get; set; }

    /// <summary>Gets or sets error counts by <see cref="AdErrorReason"/> name.</summary>
#pragma warning disable CA2227 // Serialized DTO.
    public Dictionary<string, int> ErrorReasons { get; set; } = [];
#pragma warning restore CA2227

    /// <summary>Gets or sets per-tag counters, keyed by tag id.</summary>
#pragma warning disable CA2227 // Serialized DTO.
    public Dictionary<string, AdCounters> ByTag { get; set; } = [];
#pragma warning restore CA2227

    internal new void Increment(AdEventType type)
    {
        base.Increment(type);
        if (type == AdEventType.Timeout)
        {
            Timeouts++;
        }
        else if (type == AdEventType.OptOut)
        {
            OverlayOptOuts++;
        }
    }
}
