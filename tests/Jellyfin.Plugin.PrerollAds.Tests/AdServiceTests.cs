using Jellyfin.Plugin.PrerollAds.Configuration;
using Jellyfin.Plugin.PrerollAds.Decision;

namespace Jellyfin.Plugin.PrerollAds.Tests;

public class AdServiceTests
{
    private readonly TestServices _s = new();
    private readonly Guid _user = Guid.NewGuid();

    [Fact]
    public void Decide_OptedIn_ReturnsExpandedTags()
    {
        _s.Preferences.Set(_user, true);

        var d = _s.CreateAdService().Decide(_user, Guid.NewGuid(), true, "https://srv");

        Assert.True(d.ShowAd);
        var tag = Assert.Single(d.Tags);
        Assert.Equal("sponsor", tag.Id);
        Assert.DoesNotContain("[CACHEBUSTING]", tag.Url, StringComparison.Ordinal);
        Assert.Equal(8, d.TimeoutSeconds);
    }

    [Fact]
    public void Decide_SupportMessage_DefaultCustomAndHidden()
    {
        _s.Preferences.Set(_user, true);
        var service = _s.CreateAdService();

        Assert.Equal(string.Empty, service.Decide(_user, Guid.NewGuid(), true, "https://srv").SupportMessage);

        _s.Config.Configuration.SupportMessage = "  Merci de soutenir le serveur !  ";
        Assert.Equal("Merci de soutenir le serveur !", service.Decide(_user, Guid.NewGuid(), true, "https://srv").SupportMessage);

        _s.Config.Configuration.ShowSupportMessage = false;
        Assert.Null(service.Decide(_user, Guid.NewGuid(), true, "https://srv").SupportMessage);
    }

    [Fact]
    public void Decide_NoAd_SendsNoTags()
    {
        var d = _s.CreateAdService().Decide(_user, Guid.NewGuid(), true, "https://srv");

        Assert.False(d.ShowAd);
        Assert.Equal(DecisionReason.NotOptedIn, d.Reason);
        Assert.Empty(d.Tags);
    }

    [Fact]
    public void Decide_UnknownOrHiddenItem_NoAd()
    {
        _s.Preferences.Set(_user, true);
        _s.Media.Result = null;

        Assert.False(_s.CreateAdService().Decide(_user, Guid.NewGuid(), true, "https://srv").ShowAd);
    }

    [Fact]
    public void Decide_TagsKeepWaterfallOrder_AndSkipDisabled()
    {
        _s.Preferences.Set(_user, true);
        _s.Config.Configuration.AdTags =
        [
            new AdTag { Id = "a", Url = "https://a.test/v" },
            new AdTag { Id = "off", Url = "https://off.test/v", Enabled = false },
            new AdTag { Id = "b", Url = "https://b.test/v", Engine = AdEngine.Ima },
        ];

        var d = _s.CreateAdService().Decide(_user, Guid.NewGuid(), true, "https://srv");

        Assert.Equal(["a", "b"], d.Tags.Select(t => t.Id));
        Assert.Equal(AdEngine.Ima, d.Tags[1].Engine);
    }

    [Fact]
    public void GetPreference_ReflectsDefaultExplicitAndExemption()
    {
        var service = _s.CreateAdService();
        var p = service.GetPreference(_user);
        Assert.False(p.AdsEnabled);
        Assert.False(p.IsExplicit);

        _s.Config.Configuration.ExemptUserIds = [_user];
        p = service.SetPreference(_user, true);
        Assert.True(p.AdsEnabled);
        Assert.True(p.IsExplicit);
        Assert.True(p.IsExempt);
    }
}
