using System.Security.Cryptography;
using Jellyfin.Plugin.PrerollAds.Api;
using Jellyfin.Plugin.PrerollAds.Decision;
using Jellyfin.Plugin.PrerollAds.Preferences;

namespace Jellyfin.Plugin.PrerollAds.Services;

/// <summary>
/// Glues configuration, preferences, frequency and media info together for the API.
/// </summary>
public sealed class AdService
{
    private readonly IPluginConfigurationProvider _config;
    private readonly IUserPreferenceStore _preferences;
    private readonly IAdFrequencyTracker _frequency;
    private readonly IMediaInfoResolver _media;
    private readonly TimeProvider _time;

    public AdService(
        IPluginConfigurationProvider config,
        IUserPreferenceStore preferences,
        IAdFrequencyTracker frequency,
        IMediaInfoResolver media,
        TimeProvider time)
    {
        _config = config;
        _preferences = preferences;
        _frequency = frequency;
        _media = media;
        _time = time;
    }

    /// <summary>
    /// Decides whether <paramref name="userId"/> sees an ad before <paramref name="itemId"/>.
    /// </summary>
    /// <param name="userId">The authenticated user.</param>
    /// <param name="itemId">The item about to play.</param>
    /// <param name="userInitiated">Whether the user started this playback.</param>
    /// <param name="fallbackDescriptionUrl">Server URL used when no description URL is configured.</param>
    /// <returns>The decision.</returns>
    public DecisionResponse Decide(Guid userId, Guid itemId, bool userInitiated, string fallbackDescriptionUrl)
    {
        var config = _config.Configuration;
        var media = _media.Resolve(itemId, userId) ?? new MediaInfo(MediaKind.Other, null);
        var context = new DecisionContext(
            userId,
            _preferences.Get(userId),
            media.Kind,
            media.RunTime,
            userInitiated,
            _frequency.GetLastAdShown(userId),
            _time.GetUtcNow());

        var reason = AdDecisionService.Decide(config, context);
        var timeout = Math.Clamp(config.AdLoadTimeoutSeconds, 1, 60);
        if (reason != DecisionReason.ShowAd)
        {
            return new DecisionResponse(false, reason, timeout, []);
        }

        var descriptionUrl = string.IsNullOrWhiteSpace(config.DescriptionUrl) ? fallbackDescriptionUrl : config.DescriptionUrl;
        var tags = AdDecisionService.UsableTags(config)
            .Select(t => new ClientAdTag(
                t.Id,
                t.Name,
                t.Engine,
                VastUrlBuilder.Build(t.Url, descriptionUrl, config.NonPersonalizedAds, RandomNumberGenerator.GetInt32(int.MaxValue))))
            .ToList();
        return new DecisionResponse(true, reason, timeout, tags);
    }

    /// <summary>
    /// Gets the effective preference of a user.
    /// </summary>
    /// <param name="userId">The authenticated user.</param>
    /// <returns>The preference.</returns>
    public PreferenceResponse GetPreference(Guid userId)
    {
        var config = _config.Configuration;
        var explicitChoice = _preferences.Get(userId);
        return new PreferenceResponse(
            AdDecisionService.IsAdsEnabledForUser(config, explicitChoice),
            explicitChoice is not null,
            config.ExemptUserIds.Contains(userId),
            config.Enabled);
    }

    /// <summary>
    /// Sets the preference of a user.
    /// </summary>
    /// <param name="userId">The authenticated user.</param>
    /// <param name="adsEnabled">The choice.</param>
    /// <returns>The resulting preference.</returns>
    public PreferenceResponse SetPreference(Guid userId, bool adsEnabled)
    {
        _preferences.Set(userId, adsEnabled);
        return GetPreference(userId);
    }
}
