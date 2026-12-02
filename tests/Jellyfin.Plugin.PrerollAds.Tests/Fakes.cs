using Jellyfin.Plugin.PrerollAds.Configuration;
using Jellyfin.Plugin.PrerollAds.Decision;
using Jellyfin.Plugin.PrerollAds.Preferences;
using Jellyfin.Plugin.PrerollAds.Services;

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

    public AdService CreateAdService() => new(Config, Preferences, Frequency, Media, TimeProvider.System);
}
