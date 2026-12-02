namespace Jellyfin.Plugin.PrerollAds.Decision;

/// <summary>
/// Kind of media, as far as ads are concerned.
/// </summary>
public enum MediaKind
{
    /// <summary>Anything that is not a movie or an episode.</summary>
    Other = 0,

    /// <summary>A movie.</summary>
    Movie = 1,

    /// <summary>A TV episode.</summary>
    Episode = 2,
}

/// <summary>
/// Why an ad is or is not shown. Sent to the client for debugging; contains no personal data.
/// </summary>
public enum DecisionReason
{
    /// <summary>An ad should be shown.</summary>
    ShowAd = 0,

    /// <summary>Ads are disabled server-wide.</summary>
    Disabled,

    /// <summary>No enabled ad tag is configured.</summary>
    NoAdTags,

    /// <summary>The admin exempted this user.</summary>
    AdminExempt,

    /// <summary>The user turned ads off.</summary>
    UserOptedOut,

    /// <summary>The user never turned ads on and the default is opt-in.</summary>
    NotOptedIn,

    /// <summary>The media type is not targeted.</summary>
    UnsupportedMediaType,

    /// <summary>The media is shorter than the minimum, or its runtime is unknown.</summary>
    MediaTooShort,

    /// <summary>Playback was not started by the user (auto-played next item) in once-per-session mode.</summary>
    NotUserInitiated,

    /// <summary>An ad was shown too recently in every-X-minutes mode.</summary>
    FrequencyCap,
}

/// <summary>
/// Inputs of a decision.
/// </summary>
/// <param name="UserId">The user asking.</param>
/// <param name="Preference">The user's explicit choice, if any.</param>
/// <param name="Kind">The media kind.</param>
/// <param name="RunTime">The media runtime, if known.</param>
/// <param name="UserInitiated">Whether the user started this playback themselves.</param>
/// <param name="LastAdShownAt">When the user last saw an ad start, if ever (since server start).</param>
/// <param name="Now">The current time.</param>
public sealed record DecisionContext(
    Guid UserId,
    Preferences.UserAdPreference? Preference,
    MediaKind Kind,
    TimeSpan? RunTime,
    bool UserInitiated,
    DateTimeOffset? LastAdShownAt,
    DateTimeOffset Now);
