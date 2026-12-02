using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.PrerollAds.Configuration;

/// <summary>
/// Admin configuration of the plugin. Never sent as-is to clients.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>
    /// Gets or sets a value indicating whether ads are enabled server-wide.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Gets or sets the ordered list of ad tags. They are tried as a waterfall:
    /// the client moves to the next tag on no-fill or error.
    /// </summary>
#pragma warning disable CA1819 // XmlSerializer needs settable arrays.
    public AdTag[] AdTags { get; set; } = [];

    /// <summary>
    /// Gets or sets the users the admin exempted from ads.
    /// </summary>
    public Guid[] ExemptUserIds { get; set; } = [];
#pragma warning restore CA1819

    /// <summary>
    /// Gets or sets how often an ad may be shown.
    /// </summary>
    public FrequencyMode FrequencyMode { get; set; } = FrequencyMode.OncePerSession;

    /// <summary>
    /// Gets or sets the interval used by <see cref="FrequencyMode.EveryXMinutes"/>.
    /// </summary>
    public int FrequencyMinutes { get; set; } = 30;

    /// <summary>
    /// Gets or sets the minimum media runtime, in minutes, required to show an ad.
    /// </summary>
    public int MinimumMediaDurationMinutes { get; set; } = 10;

    /// <summary>
    /// Gets or sets a value indicating whether ads play before movies.
    /// </summary>
    public bool ApplyToMovies { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether ads play before episodes.
    /// </summary>
    public bool ApplyToEpisodes { get; set; } = true;

    /// <summary>
    /// Gets or sets the maximum time, in seconds, the client waits for an ad to start
    /// before giving up and playing the media.
    /// </summary>
    public int AdLoadTimeoutSeconds { get; set; } = 8;

    /// <summary>
    /// Gets or sets a value indicating whether non-personalized ads are requested (npa=1).
    /// </summary>
    public bool NonPersonalizedAds { get; set; } = true;

    /// <summary>
    /// Gets or sets what users who never made a choice get.
    /// </summary>
    public DefaultAdPolicy DefaultPolicy { get; set; } = DefaultAdPolicy.OptIn;

    /// <summary>
    /// Gets or sets a value indicating whether a banner explaining why ads are shown is displayed on the ad.
    /// </summary>
    public bool ShowSupportMessage { get; set; } = true;

    /// <summary>
    /// Gets or sets the banner text. Empty: a default text in the user's language
    /// ("This ad helps keep this server free...").
    /// </summary>
    public string SupportMessage { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the value of the description_url macro. When empty, the server's
    /// public URL as seen by the client is used.
    /// </summary>
    public string DescriptionUrl { get; set; } = string.Empty;
}
