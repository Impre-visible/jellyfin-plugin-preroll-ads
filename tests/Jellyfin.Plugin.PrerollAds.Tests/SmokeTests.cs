namespace Jellyfin.Plugin.PrerollAds.Tests;

public class SmokeTests
{
    [Fact]
    public void PluginId_IsStable()
    {
        Assert.Equal("37cf3d99-c8ea-4c61-8cf1-b0f3b68725fd", Plugin.PluginId.ToString());
    }
}
