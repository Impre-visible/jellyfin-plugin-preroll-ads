using Jellyfin.Plugin.PrerollAds.Configuration;

namespace Jellyfin.Plugin.PrerollAds.Decision;

/// <summary>
/// Pure decision logic: should this user see an ad before this item?
/// </summary>
public static class AdDecisionService
{
    /// <summary>
    /// Returns whether the user's effective choice is to see ads.
    /// </summary>
    /// <param name="config">The plugin configuration.</param>
    /// <param name="preference">The user's explicit choice, if any.</param>
    /// <returns>True when ads are accepted.</returns>
    public static bool IsAdsEnabledForUser(PluginConfiguration config, Preferences.UserAdPreference? preference)
    {
        ArgumentNullException.ThrowIfNull(config);
        return preference?.AdsEnabled ?? config.DefaultPolicy == DefaultAdPolicy.OptOut;
    }

    /// <summary>
    /// Decides whether to show an ad. Checks run from the cheapest / most global to the most specific.
    /// </summary>
    /// <param name="config">The plugin configuration.</param>
    /// <param name="context">The decision inputs.</param>
    /// <returns>The reason; <see cref="DecisionReason.ShowAd"/> means show one.</returns>
    public static DecisionReason Decide(PluginConfiguration config, DecisionContext context)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(context);

        if (!config.Enabled)
        {
            return DecisionReason.Disabled;
        }

        if (!HasUsableTag(config))
        {
            return DecisionReason.NoAdTags;
        }

        if (config.ExemptUserIds.Contains(context.UserId))
        {
            return DecisionReason.AdminExempt;
        }

        if (!IsAdsEnabledForUser(config, context.Preference))
        {
            return context.Preference is null ? DecisionReason.NotOptedIn : DecisionReason.UserOptedOut;
        }

        var kindTargeted = context.Kind switch
        {
            MediaKind.Movie => config.ApplyToMovies,
            MediaKind.Episode => config.ApplyToEpisodes,
            _ => false,
        };
        if (!kindTargeted)
        {
            return DecisionReason.UnsupportedMediaType;
        }

        if (config.MinimumMediaDurationMinutes > 0
            && (context.RunTime is null || context.RunTime.Value < TimeSpan.FromMinutes(config.MinimumMediaDurationMinutes)))
        {
            return DecisionReason.MediaTooShort;
        }

        return config.FrequencyMode switch
        {
            FrequencyMode.EveryPlayback => DecisionReason.ShowAd,
            FrequencyMode.OncePerSession => context.UserInitiated ? DecisionReason.ShowAd : DecisionReason.NotUserInitiated,
            FrequencyMode.EveryXMinutes => context.LastAdShownAt is null
                || context.Now - context.LastAdShownAt.Value >= TimeSpan.FromMinutes(Math.Max(0, config.FrequencyMinutes))
                    ? DecisionReason.ShowAd
                    : DecisionReason.FrequencyCap,
            _ => DecisionReason.ShowAd,
        };
    }

    /// <summary>
    /// Gets the enabled tags with a URL, in waterfall order.
    /// </summary>
    /// <param name="config">The plugin configuration.</param>
    /// <returns>The usable tags.</returns>
    public static IEnumerable<AdTag> UsableTags(PluginConfiguration config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return config.AdTags.Where(t => t.Enabled && Uri.TryCreate(t.Url, UriKind.Absolute, out var u)
            && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp));
    }

    private static bool HasUsableTag(PluginConfiguration config) => UsableTags(config).Any();
}
