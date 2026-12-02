using Jellyfin.Plugin.PrerollAds.Configuration;
using Jellyfin.Plugin.PrerollAds.Decision;
using Jellyfin.Plugin.PrerollAds.Preferences;
using Jellyfin.Plugin.PrerollAds.Services;
using Jellyfin.Plugin.PrerollAds.Stats;
using Microsoft.Extensions.Time.Testing;

namespace Jellyfin.Plugin.PrerollAds.Tests;

internal sealed class FakeConfigProvider : IPluginConfigurationProvider
{
    public PluginConfiguration Configuration { get; set; } = new()
    {
        Enabled = true,
        DefaultPolicy = DefaultAdPolicy.OptIn,
        FrequencyMode = FrequencyMode.EveryPlayback,
        AdTags = [new AdTag { Id = "sponsor", Name = "Sponsor", Url = "https://ads.example.com/vast.xml?cb=[CACHEBUSTING]" }],
    };
}

internal sealed class InMemoryPreferenceStore : IUserPreferenceStore
{
    private readonly Dictionary<Guid, UserAdPreference> _map = [];

    public UserAdPreference? Get(Guid userId) => _map.GetValueOrDefault(userId);

    public UserAdPreference Set(Guid userId, bool adsEnabled) => _map[userId] = new UserAdPreference(adsEnabled, DateTimeOffset.UnixEpoch);

    public void Remove(Guid userId) => _map.Remove(userId);

    public IReadOnlyDictionary<Guid, UserAdPreference> GetAll() => new Dictionary<Guid, UserAdPreference>(_map);
}

internal sealed class FakeMediaResolver : IMediaInfoResolver
{
    public MediaInfo? Result { get; set; } = new(MediaKind.Movie, TimeSpan.FromMinutes(100));

    public MediaInfo? Resolve(Guid itemId, Guid userId) => Result;
}

internal sealed class TestServices
{
    public FakeConfigProvider Config { get; } = new();

    public InMemoryPreferenceStore Preferences { get; } = new();

    public InMemoryAdFrequencyTracker Frequency { get; } = new();

    public FakeMediaResolver Media { get; } = new();

    public InMemoryStatsStore Stats { get; } = new();

    public FakeTimeProvider Time { get; } = new(new DateTimeOffset(2026, 12, 2, 20, 0, 0, TimeSpan.Zero));

    public AdService CreateAdService() => new(Config, Preferences, Frequency, Media, Stats, Time);
}

internal sealed class InMemoryStatsStore : IStatsStore
{
    public List<(DateOnly Day, AdEventType Type, string? TagId, AdErrorReason? Reason)> Events { get; } = [];

    public int? OptedOutUsers { get; private set; }

    public void Record(DateOnly day, AdEventType type, string? tagId, AdErrorReason? reason = null) => Events.Add((day, type, tagId, reason));

    public void SetOptedOutUsers(DateOnly day, int count) => OptedOutUsers = count;

    public IReadOnlyList<KeyValuePair<DateOnly, DailyStats>> GetRange(DateOnly today, int days) => [];
}
