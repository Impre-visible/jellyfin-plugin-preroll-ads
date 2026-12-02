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

/// <summary>
/// Why a tag failed (reported with <see cref="AdEventType.Error"/>). A fixed list so clients
/// cannot add arbitrary keys to the stats.
/// </summary>
public enum AdErrorReason
{
    /// <summary>Anything else.</summary>
    Other = 0,

    /// <summary>The VAST request failed: network, ad blocker or DNS filter, CORS, timeout, invalid XML.</summary>
    VastFetch,

    /// <summary>The ad server answered with no ad (or no playable media).</summary>
    NoFill,

    /// <summary>The ad video could not be played.</summary>
    Media,

    /// <summary>The browser refused to autoplay the ad, even muted.</summary>
    Autoplay,

    /// <summary>The Google IMA SDK could not be loaded (often an ad blocker).</summary>
    SdkLoad,

    /// <summary>The built-in VAST library could not be loaded from the server.</summary>
    ScriptLoad,

    /// <summary>The ad stopped progressing or ran too long.</summary>
    Stall,
}
