using System.Text.Json;
using Jellyfin.Plugin.PrerollAds.Configuration;
using Jellyfin.Plugin.PrerollAds.Stats;
using Microsoft.Extensions.Logging.Abstractions;

namespace Jellyfin.Plugin.PrerollAds.Tests;

public sealed class StatsTests : IDisposable
{
    private static readonly DateOnly Today = new(2026, 12, 2);
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "prerollads-stats-" + Guid.NewGuid().ToString("N"));
    private readonly TestServices _s = new();

    private string FilePath => Path.Combine(_dir, "stats.json");

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private JsonStatsStore Store() => new(FilePath, NullLogger<JsonStatsStore>.Instance);

    [Fact]
    public void Store_CountsPerDayAndPerTag_AndPersists()
    {
        var store = Store();
        store.Record(Today, AdEventType.Impression, "a");
        store.Record(Today, AdEventType.Complete, "a");
        store.Record(Today, AdEventType.Error, "b");
        store.Record(Today, AdEventType.Timeout, null);
        store.Record(Today, AdEventType.OptOut, null);
        store.Record(Today.AddDays(-1), AdEventType.Impression, "a");

        var days = Store().GetRange(Today, 2);

        Assert.Equal(2, days.Count);
        var today = days[1].Value;
        Assert.Equal(1, today.Impressions);
        Assert.Equal(1, today.Completes);
        Assert.Equal(1, today.Errors);
        Assert.Equal(1, today.Timeouts);
        Assert.Equal(1, today.OverlayOptOuts);
        Assert.Equal(1, today.ByTag["a"].Completes);
        Assert.Equal(1, today.ByTag["b"].Errors);
        Assert.Equal(1, days[0].Value.Impressions);
    }

    [Fact]
    public void Store_CarriesOptedOutUsersForward()
    {
        var store = Store();
        store.SetOptedOutUsers(Today.AddDays(-5), 3);
        store.SetOptedOutUsers(Today.AddDays(-1), 4);

        var days = store.GetRange(Today, 3);

        Assert.Equal([3, 4, 4], days.Select(d => d.Value.OptedOutUsers));
    }

    [Fact]
    public void Store_FileContainsNoUserIds()
    {
        var user = Guid.NewGuid();
        _s.Config.Configuration.AdTags = [new AdTag { Id = "a", Url = "https://a.test/v" }];
        var service = new Services.AdService(_s.Config, _s.Preferences, _s.Frequency, _s.Media, Store(), _s.Time);

        service.SetPreference(user, false);
        service.RecordEvent(user, AdEventType.Impression, "a");

        var json = File.ReadAllText(FilePath);
        Assert.DoesNotContain(user.ToString(), json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(user.ToString("N"), json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RecordEvent_Impression_FeedsFrequencyTracker()
    {
        var user = Guid.NewGuid();
        _s.CreateAdService().RecordEvent(user, AdEventType.Impression, null);

        Assert.Equal(_s.Time.GetUtcNow(), _s.Frequency.GetLastAdShown(user));
    }

    [Fact]
    public void RecordEvent_Error_DoesNotConsumeFrequency()
    {
        var user = Guid.NewGuid();
        _s.CreateAdService().RecordEvent(user, AdEventType.Error, null);

        Assert.Null(_s.Frequency.GetLastAdShown(user));
    }

    [Fact]
    public void RecordEvent_UnknownTagId_IsDropped()
    {
        _s.CreateAdService().RecordEvent(Guid.NewGuid(), AdEventType.Impression, "attacker-controlled-key");

        Assert.Null(Assert.Single(_s.Stats.Events).TagId);
    }

    [Fact]
    public void RecordEvent_RateLimitedPerUser()
    {
        var service = _s.CreateAdService();
        var spammer = Guid.NewGuid();
        for (var i = 0; i < Services.AdService.MaxEventsPerUserPerHour; i++)
        {
            Assert.True(service.RecordEvent(spammer, AdEventType.Complete, null));
        }

        Assert.False(service.RecordEvent(spammer, AdEventType.Complete, null));
        Assert.True(service.RecordEvent(Guid.NewGuid(), AdEventType.Complete, null));

        _s.Time.Advance(TimeSpan.FromHours(1));
        Assert.True(service.RecordEvent(spammer, AdEventType.Complete, null));
    }

    [Fact]
    public void SetPreference_UpdatesOptedOutCount()
    {
        var service = _s.CreateAdService();
        service.SetPreference(Guid.NewGuid(), false);
        service.SetPreference(Guid.NewGuid(), false);
        service.SetPreference(Guid.NewGuid(), true);

        Assert.Equal(2, _s.Stats.OptedOutUsers);
    }

    [Theory]
    [InlineData("VastFetch", AdErrorReason.VastFetch)]
    [InlineData("nofill", AdErrorReason.NoFill)]
    [InlineData(null, AdErrorReason.Other)]
    [InlineData("<script>", AdErrorReason.Other)]
    [InlineData("42", AdErrorReason.Other)]
    public void RecordEvent_ErrorReason_IsFromAFixedList(string? sent, AdErrorReason expected)
    {
        _s.CreateAdService().RecordEvent(Guid.NewGuid(), AdEventType.Error, null, sent);

        Assert.Equal(expected, Assert.Single(_s.Stats.Events).Reason);
    }

    [Fact]
    public void RecordEvent_NonError_HasNoReason()
    {
        _s.CreateAdService().RecordEvent(Guid.NewGuid(), AdEventType.Complete, null, "VastFetch");

        Assert.Null(Assert.Single(_s.Stats.Events).Reason);
    }

    [Fact]
    public void Store_CountsErrorReasons()
    {
        var store = Store();
        store.Record(Today, AdEventType.Error, null, AdErrorReason.VastFetch);
        store.Record(Today, AdEventType.Error, null, AdErrorReason.VastFetch);
        store.Record(Today, AdEventType.Error, null, AdErrorReason.NoFill);

        var today = Store().GetRange(Today, 1)[0].Value;

        Assert.Equal(3, today.Errors);
        Assert.Equal(2, today.ErrorReasons["VastFetch"]);
        Assert.Equal(1, today.ErrorReasons["NoFill"]);
    }

    [Fact]
    public void DailyStats_SerializesWithoutSurprises()
    {
        var json = JsonSerializer.Serialize(new DailyStats { Impressions = 2 });
        Assert.Contains("\"Impressions\":2", json, StringComparison.Ordinal);
    }
}
