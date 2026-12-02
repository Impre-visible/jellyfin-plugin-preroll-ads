namespace Jellyfin.Plugin.PrerollAds.Configuration;

/// <summary>
/// One ad source in the waterfall.
/// </summary>
public class AdTag
{
    /// <summary>
    /// Gets or sets a stable identifier, used in stats.
    /// </summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// Gets or sets the display name (e.g. "Direct sponsor", "Ad Manager").
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the VAST tag URL. May contain macros ([CACHEBUSTING], [DESCRIPTION_URL], [NPA]...).
    /// </summary>
    public string Url { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the engine used to play this tag.
    /// </summary>
    public AdEngine Engine { get; set; } = AdEngine.Vast;

    /// <summary>
    /// Gets or sets a value indicating whether this tag is used.
    /// </summary>
    public bool Enabled { get; set; } = true;
}
