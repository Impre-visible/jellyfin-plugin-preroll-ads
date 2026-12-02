using System.Text.Json.Serialization;
using Jellyfin.Plugin.PrerollAds.Configuration;
using Jellyfin.Plugin.PrerollAds.Decision;
using Jellyfin.Plugin.PrerollAds.Stats;

namespace Jellyfin.Plugin.PrerollAds.Api;

/// <summary>
/// A tag as sent to the client, macros already expanded.
/// </summary>
/// <param name="Id">Tag id (for stats).</param>
/// <param name="Name">Display name.</param>
/// <param name="Engine">Engine to use.</param>
/// <param name="Url">Ready-to-request VAST URL.</param>
public sealed record ClientAdTag(
    string Id,
    string Name,
    [property: JsonConverter(typeof(JsonStringEnumConverter<AdEngine>))] AdEngine Engine,
    string Url);

/// <summary>
/// Answer to "should I play an ad before this item?". Contains no admin-only data.
/// </summary>
/// <param name="ShowAd">Whether to play an ad.</param>
/// <param name="Reason">Why (for debugging).</param>
/// <param name="TimeoutSeconds">Max wait for an ad to start.</param>
/// <param name="Tags">Waterfall of tags to try in order; empty when no ad.</param>
/// <param name="SupportMessage">Banner text shown on the ad: null for no banner, empty for the client's default text in the user's language.</param>
public sealed record DecisionResponse(
    bool ShowAd,
    [property: JsonConverter(typeof(JsonStringEnumConverter<DecisionReason>))] DecisionReason Reason,
    int TimeoutSeconds,
    IReadOnlyList<ClientAdTag> Tags,
    string? SupportMessage = null);

/// <summary>
/// The current user's effective ad preference.
/// </summary>
/// <param name="AdsEnabled">Effective choice (explicit or default).</param>
/// <param name="IsExplicit">Whether the user made the choice themselves.</param>
/// <param name="IsExempt">Whether the admin exempted the user (they never see ads).</param>
/// <param name="PluginEnabled">Whether ads are enabled server-wide.</param>
public sealed record PreferenceResponse(bool AdsEnabled, bool IsExplicit, bool IsExempt, bool PluginEnabled);

/// <summary>
/// Body of a preference update.
/// </summary>
public sealed class PreferenceRequest
{
    /// <summary>Gets or sets a value indicating whether the user accepts ads.</summary>
    public bool AdsEnabled { get; set; }
}

/// <summary>
/// A user's choice, for the admin page.
/// </summary>
/// <param name="UserId">The user id.</param>
/// <param name="UserName">The user name, if the user still exists.</param>
/// <param name="AdsEnabled">The choice.</param>
/// <param name="UpdatedAt">When it was made.</param>
public sealed record AdminPreferenceEntry(Guid UserId, string? UserName, bool AdsEnabled, DateTimeOffset UpdatedAt);

/// <summary>
/// An ad event reported by the client.
/// </summary>
public sealed class AdEventRequest
{
    /// <summary>Gets or sets the event type.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<AdEventType>))]
    public AdEventType Type { get; set; }

    /// <summary>Gets or sets the tag id, if the event relates to a tag.</summary>
    public string? TagId { get; set; }

    /// <summary>Gets or sets why a tag failed (error events): an <see cref="AdErrorReason"/> name.</summary>
    public string? Reason { get; set; }
}

/// <summary>
/// One day of stats, for the admin page.
/// </summary>
/// <param name="Date">The day (UTC), yyyy-MM-dd.</param>
/// <param name="Stats">The counters.</param>
public sealed record StatsDay(string Date, DailyStats Stats);

/// <summary>
/// Plugin health, for the admin page.
/// </summary>
/// <param name="FileTransformationRegistered">Whether the client script is injected via File Transformation.</param>
/// <param name="Error">Why injection failed, if it did.</param>
/// <param name="Version">Plugin version.</param>
public sealed record StatusResponse(bool FileTransformationRegistered, string? Error, string Version);
