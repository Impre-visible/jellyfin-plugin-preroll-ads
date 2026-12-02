using Jellyfin.Plugin.PrerollAds.Configuration;
using Jellyfin.Plugin.PrerollAds.Decision;
using Jellyfin.Plugin.PrerollAds.Preferences;

namespace Jellyfin.Plugin.PrerollAds.Tests;

public class AdDecisionServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 20, 0, 0, TimeSpan.Zero);
    private static readonly Guid User = Guid.NewGuid();

    private static PluginConfiguration Config(Action<PluginConfiguration>? tweak = null)
    {
        var c = new PluginConfiguration
        {
            Enabled = true,
            DefaultPolicy = DefaultAdPolicy.OptOut,
            FrequencyMode = FrequencyMode.EveryPlayback,
            MinimumMediaDurationMinutes = 10,
            AdTags = [new AdTag { Name = "t", Url = "https://ads.example.com/vast.xml" }],
        };
        tweak?.Invoke(c);
        return c;
    }

    private static DecisionContext Ctx(
        UserAdPreference? pref = null,
        MediaKind kind = MediaKind.Movie,
        double? runtimeMinutes = 90,
        bool userInitiated = true,
        DateTimeOffset? lastAd = null,
        Guid? user = null) =>
        new(user ?? User, pref, kind, runtimeMinutes is null ? null : TimeSpan.FromMinutes(runtimeMinutes.Value), userInitiated, lastAd, Now);

    private static UserAdPreference Pref(bool enabled) => new(enabled, Now);

    [Fact]
    public void AllConditionsMet_ShowsAd() =>
        Assert.Equal(DecisionReason.ShowAd, AdDecisionService.Decide(Config(), Ctx()));

    // ---- Global activation ----

    [Fact]
    public void GloballyDisabled_NoAd_EvenIfUserOptedIn() =>
        Assert.Equal(DecisionReason.Disabled, AdDecisionService.Decide(Config(c => c.Enabled = false), Ctx(Pref(true))));

    [Fact]
    public void NoTags_NoAd() =>
        Assert.Equal(DecisionReason.NoAdTags, AdDecisionService.Decide(Config(c => c.AdTags = []), Ctx()));

    [Fact]
    public void OnlyDisabledOrInvalidTags_NoAd() =>
        Assert.Equal(
            DecisionReason.NoAdTags,
            AdDecisionService.Decide(
                Config(c => c.AdTags =
                [
                    new AdTag { Url = "https://ads.example.com/a", Enabled = false },
                    new AdTag { Url = "not a url" },
                    new AdTag { Url = "javascript:alert(1)" },
                ]),
                Ctx()));

    // ---- Admin exemption ----

    [Fact]
    public void AdminExempt_NoAd_EvenIfUserOptedIn() =>
        Assert.Equal(
            DecisionReason.AdminExempt,
            AdDecisionService.Decide(Config(c => c.ExemptUserIds = [User]), Ctx(Pref(true))));

    [Fact]
    public void OtherUserExempt_DoesNotAffectThisUser() =>
        Assert.Equal(
            DecisionReason.ShowAd,
            AdDecisionService.Decide(Config(c => c.ExemptUserIds = [Guid.NewGuid()]), Ctx()));

    // ---- User preference & default policy ----

    [Fact]
    public void UserOptedOut_NoAd() =>
        Assert.Equal(DecisionReason.UserOptedOut, AdDecisionService.Decide(Config(), Ctx(Pref(false))));

    [Fact]
    public void OptInDefault_NoChoice_NoAd() =>
        Assert.Equal(
            DecisionReason.NotOptedIn,
            AdDecisionService.Decide(Config(c => c.DefaultPolicy = DefaultAdPolicy.OptIn), Ctx()));

    [Fact]
    public void OptInDefault_UserOptedIn_ShowsAd() =>
        Assert.Equal(
            DecisionReason.ShowAd,
            AdDecisionService.Decide(Config(c => c.DefaultPolicy = DefaultAdPolicy.OptIn), Ctx(Pref(true))));

    [Fact]
    public void OptOutDefault_NoChoice_ShowsAd() =>
        Assert.Equal(DecisionReason.ShowAd, AdDecisionService.Decide(Config(), Ctx()));

    [Fact]
    public void OptOutDefault_UserOptedOut_NoAd() =>
        Assert.Equal(DecisionReason.UserOptedOut, AdDecisionService.Decide(Config(), Ctx(Pref(false))));

    [Fact]
    public void PluginDefault_IsOptIn() =>
        Assert.Equal(DefaultAdPolicy.OptIn, new PluginConfiguration().DefaultPolicy);

    [Theory]
    [InlineData(DefaultAdPolicy.OptIn, null, false)]
    [InlineData(DefaultAdPolicy.OptIn, true, true)]
    [InlineData(DefaultAdPolicy.OptIn, false, false)]
    [InlineData(DefaultAdPolicy.OptOut, null, true)]
    [InlineData(DefaultAdPolicy.OptOut, true, true)]
    [InlineData(DefaultAdPolicy.OptOut, false, false)]
    public void IsAdsEnabledForUser_Matrix(DefaultAdPolicy policy, bool? choice, bool expected) =>
        Assert.Equal(
            expected,
            AdDecisionService.IsAdsEnabledForUser(
                Config(c => c.DefaultPolicy = policy),
                choice is null ? null : Pref(choice.Value)));

    // ---- Media type & duration ----

    [Fact]
    public void MoviesDisabled_NoAdBeforeMovie() =>
        Assert.Equal(
            DecisionReason.UnsupportedMediaType,
            AdDecisionService.Decide(Config(c => c.ApplyToMovies = false), Ctx(kind: MediaKind.Movie)));

    [Fact]
    public void EpisodesDisabled_NoAdBeforeEpisode() =>
        Assert.Equal(
            DecisionReason.UnsupportedMediaType,
            AdDecisionService.Decide(Config(c => c.ApplyToEpisodes = false), Ctx(kind: MediaKind.Episode)));

    [Fact]
    public void OtherMedia_NoAd() =>
        Assert.Equal(DecisionReason.UnsupportedMediaType, AdDecisionService.Decide(Config(), Ctx(kind: MediaKind.Other)));

    [Theory]
    [InlineData(9.9, DecisionReason.MediaTooShort)]
    [InlineData(10.0, DecisionReason.ShowAd)]
    [InlineData(null, DecisionReason.MediaTooShort)]
    public void MinimumDuration(double? runtime, DecisionReason expected) =>
        Assert.Equal(expected, AdDecisionService.Decide(Config(), Ctx(runtimeMinutes: runtime)));

    [Fact]
    public void NoMinimumDuration_UnknownRuntimeAllowed() =>
        Assert.Equal(
            DecisionReason.ShowAd,
            AdDecisionService.Decide(Config(c => c.MinimumMediaDurationMinutes = 0), Ctx(runtimeMinutes: null)));

    // ---- Frequency ----

    [Fact]
    public void EveryPlayback_AutoNextItem_ShowsAd() =>
        Assert.Equal(DecisionReason.ShowAd, AdDecisionService.Decide(Config(), Ctx(userInitiated: false, lastAd: Now)));

    [Fact]
    public void OncePerSession_UserStartedPlayback_ShowsAd() =>
        Assert.Equal(
            DecisionReason.ShowAd,
            AdDecisionService.Decide(Config(c => c.FrequencyMode = FrequencyMode.OncePerSession), Ctx(userInitiated: true, lastAd: Now)));

    [Fact]
    public void OncePerSession_AutoNextEpisode_NoAd() =>
        Assert.Equal(
            DecisionReason.NotUserInitiated,
            AdDecisionService.Decide(Config(c => c.FrequencyMode = FrequencyMode.OncePerSession), Ctx(kind: MediaKind.Episode, userInitiated: false)));

    [Theory]
    [InlineData(null, DecisionReason.ShowAd)]
    [InlineData(29.9, DecisionReason.FrequencyCap)]
    [InlineData(30.0, DecisionReason.ShowAd)]
    [InlineData(120.0, DecisionReason.ShowAd)]
    public void EveryXMinutes(double? minutesSinceLastAd, DecisionReason expected)
    {
        var config = Config(c =>
        {
            c.FrequencyMode = FrequencyMode.EveryXMinutes;
            c.FrequencyMinutes = 30;
        });
        DateTimeOffset? lastAd = minutesSinceLastAd is null ? null : Now - TimeSpan.FromMinutes(minutesSinceLastAd.Value);

        Assert.Equal(expected, AdDecisionService.Decide(config, Ctx(lastAd: lastAd, userInitiated: false)));
    }

    [Fact]
    public void FrequencyTracker_IsPerUser()
    {
        var tracker = new InMemoryAdFrequencyTracker();
        var other = Guid.NewGuid();
        tracker.RecordAdShown(User, Now);

        Assert.Equal(Now, tracker.GetLastAdShown(User));
        Assert.Null(tracker.GetLastAdShown(other));
    }
}
