namespace Jellyfin.Plugin.PrerollAds.Configuration;

/// <summary>
/// Engine used by the client to play a tag.
/// </summary>
public enum AdEngine
{
    /// <summary>Built-in VAST player (vast-client, self-hosted, no third-party script).</summary>
    Vast = 0,

    /// <summary>Google IMA HTML5 SDK, loaded from imasdk.googleapis.com.</summary>
    Ima = 1,
}

/// <summary>
/// How often ads may be shown.
/// </summary>
public enum FrequencyMode
{
    /// <summary>Before every item, including auto-played next episodes.</summary>
    EveryPlayback = 0,

    /// <summary>Only when the user starts playback themselves; not before auto-played next items.</summary>
    OncePerSession = 1,

    /// <summary>At most once every <see cref="PluginConfiguration.FrequencyMinutes"/> minutes per user.</summary>
    EveryXMinutes = 2,
}

/// <summary>
/// What users who never made a choice get.
/// </summary>
public enum DefaultAdPolicy
{
    /// <summary>Ads are off until the user turns them on.</summary>
    OptIn = 0,

    /// <summary>Ads are on until the user turns them off.</summary>
    OptOut = 1,
}
