using Jellyfin.Plugin.PrerollAds.Decision;

namespace Jellyfin.Plugin.PrerollAds.Tests;

public class VastUrlBuilderTests
{
    private const string Desc = "https://media.example.com/web/";

    [Theory]
    [InlineData("https://a.test/vast?cb=[CACHEBUSTING]", "https://a.test/vast?cb=42")]
    [InlineData("https://a.test/vast?cb=[cachebuster]", "https://a.test/vast?cb=42")]
    [InlineData("https://a.test/vast?cb={TIMESTAMP}", "https://a.test/vast?cb=42")]
    [InlineData("https://a.test/vast?d=[DESCRIPTION_URL]&npa=[NPA]", "https://a.test/vast?d=https%3A%2F%2Fmedia.example.com%2Fweb%2F&npa=1")]
    [InlineData("https://a.test/static.xml", "https://a.test/static.xml")]
    public void ExpandsMacros(string input, string expected) =>
        Assert.Equal(expected, VastUrlBuilder.Build(input, Desc, nonPersonalized: true, cacheBuster: 42));

    [Fact]
    public void NpaMacro_Personalized_IsZero() =>
        Assert.Equal("https://a.test/v?npa=0", VastUrlBuilder.Build("https://a.test/v?npa=[NPA]", Desc, false, 1));

    [Fact]
    public void GoogleAdManager_FillsEmptyParamsAndAppendsNpa()
    {
        var url = VastUrlBuilder.Build(
            "https://pubads.g.doubleclick.net/gampad/ads?iu=/1/x&env=vp&correlator=&description_url=",
            Desc,
            nonPersonalized: true,
            cacheBuster: 7);

        Assert.Equal(
            "https://pubads.g.doubleclick.net/gampad/ads?iu=/1/x&env=vp&correlator=7&description_url=https%3A%2F%2Fmedia.example.com%2Fweb%2F&npa=1",
            url);
    }

    [Fact]
    public void GoogleAdManager_KeepsExistingValues()
    {
        var input = "https://pubads.g.doubleclick.net/gampad/ads?iu=/1/x&correlator=123&description_url=https%3A%2F%2Fx&npa=0";
        Assert.Equal(input, VastUrlBuilder.Build(input, Desc, nonPersonalized: true, cacheBuster: 7));
    }

    [Fact]
    public void GoogleAdManager_NotPersonalizedFalse_DoesNotAppendNpa() =>
        Assert.DoesNotContain("npa", VastUrlBuilder.Build("https://pubads.g.doubleclick.net/gampad/ads?iu=/1/x", Desc, false, 7), StringComparison.Ordinal);
}
