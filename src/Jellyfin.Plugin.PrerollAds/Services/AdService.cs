using System.Collections.Concurrent;
using System.Security.Cryptography;
using Jellyfin.Plugin.PrerollAds.Api;
using Jellyfin.Plugin.PrerollAds.Decision;
using Jellyfin.Plugin.PrerollAds.Preferences;
using Jellyfin.Plugin.PrerollAds.Stats;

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
    private readonly IStatsStore _stats;
    private readonly TimeProvider _time;
    private readonly ConcurrentDictionary<Guid, EventBudget> _eventBudgets = new();

    /// <summary>Max events accepted per user per hour, so one client cannot inflate the stats.</summary>
    internal const int MaxEventsPerUserPerHour = 120;

    public AdService(
        IPluginConfigurationProvider config,
        IUserPreferenceStore preferences,
        IAdFrequencyTracker frequency,
        IMediaInfoResolver media,
        IStatsStore stats,
        TimeProvider time)
    {
        _config = config;
        _preferences = preferences;
        _frequency = frequency;
        _media = media;
        _stats = stats;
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
        var supportMessage = config.ShowSupportMessage ? (config.SupportMessage ?? string.Empty).Trim() : null;
        return new DecisionResponse(true, reason, timeout, tags, supportMessage);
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
        RefreshOptedOutCount();
        return GetPreference(userId);
    }

    /// <summary>
    /// Records an ad event reported by the client.
    /// </summary>
    /// <param name="userId">The authenticated user (used for frequency and rate limiting only, never stored in stats).</param>
    /// <param name="type">The event.</param>
    /// <param name="tagId">The tag, if any.</param>
    /// <param name="reason">Why it failed (error events), as sent by the client; unknown values count as Other.</param>
    /// <returns>False when the event was dropped by the rate limit.</returns>
    public bool RecordEvent(Guid userId, AdEventType type, string? tagId, string? reason = null)
    {
        var now = _time.GetUtcNow();
        var budget = _eventBudgets.GetOrAdd(userId, _ => new EventBudget());
        if (!budget.TryConsume(now))
        {
            return false;
        }

        if (type == AdEventType.Impression)
        {
            _frequency.RecordAdShown(userId, now);
        }

        // Only known tag ids are kept, so clients cannot add arbitrary keys to the stats file.
        var knownTag = tagId is not null && _config.Configuration.AdTags.Any(t => t.Id == tagId) ? tagId : null;
        AdErrorReason? errorReason = null;
        if (type == AdEventType.Error)
        {
            errorReason = Enum.TryParse<AdErrorReason>(reason, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed)
                ? parsed
                : AdErrorReason.Other;
        }

        _stats.Record(DateOnly.FromDateTime(now.UtcDateTime), type, knownTag, errorReason);
        return true;
    }

    /// <summary>
    /// Gets the stats of the last days.
    /// </summary>
    /// <param name="days">How many days.</param>
    /// <returns>The days, oldest first.</returns>
    public IReadOnlyList<KeyValuePair<DateOnly, DailyStats>> GetStats(int days)
    {
        RefreshOptedOutCount();
        return _stats.GetRange(DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime), days);
    }

    private void RefreshOptedOutCount() =>
        _stats.SetOptedOutUsers(
            DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime),
            _preferences.GetAll().Count(kv => !kv.Value.AdsEnabled));

    private sealed class EventBudget
    {
        private readonly Lock _lock = new();
        private DateTimeOffset _windowStart;
        private int _count;

        public bool TryConsume(DateTimeOffset now)
        {
            lock (_lock)
            {
                if (now - _windowStart >= TimeSpan.FromHours(1))
                {
                    _windowStart = now;
                    _count = 0;
                }

                return ++_count <= MaxEventsPerUserPerHour;
            }
        }
    }
}
