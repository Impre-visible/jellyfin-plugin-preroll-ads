namespace Jellyfin.Plugin.PrerollAds.Stats;

/// <summary>
/// Events reported by the client.
/// </summary>
public enum AdEventType
{
    /// <summary>An ad started playing.</summary>
    Impression = 0,

    /// <summary>An ad played to the end.</summary>
    Complete,

    /// <summary>The user skipped an ad.</summary>
    Skip,

    /// <summary>A tag failed (no fill, network, media error).</summary>
    Error,

    /// <summary>No ad started before the timeout.</summary>
    Timeout,

    /// <summary>The user clicked "Don't show ads anymore" on the overlay.</summary>
    OptOut,
}
