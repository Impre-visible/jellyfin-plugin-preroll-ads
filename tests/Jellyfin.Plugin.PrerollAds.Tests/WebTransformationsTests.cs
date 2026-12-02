using System.Text.Json.Nodes;
using Jellyfin.Plugin.PrerollAds.Injection;

namespace Jellyfin.Plugin.PrerollAds.Tests;

public class WebTransformationsTests
{
    private const string Index = "<!DOCTYPE html><html><head><script defer src=\"main.bundle.js\"></script></head><body></body></html>";

    [Fact]
    public void IndexHtml_InjectsScriptBeforeHeadClose()
    {
        var result = WebTransformations.TransformIndexHtml(new TransformPayload { Contents = Index });

        Assert.Contains(WebTransformations.ScriptTag + "</head>", result, StringComparison.Ordinal);
        Assert.DoesNotContain("defer " + WebTransformations.ScriptMarker, result, StringComparison.Ordinal);
    }

    [Fact]
    public void IndexHtml_IsIdempotent()
    {
        var once = WebTransformations.TransformIndexHtml(new TransformPayload { Contents = Index });
        var twice = WebTransformations.TransformIndexHtml(new TransformPayload { Contents = once });

        Assert.Equal(once, twice);
    }

    [Fact]
    public void IndexHtml_UsesRelativeUrlForBaseUrlSupport() =>
        Assert.Contains("src=\"../PrerollAds/ClientScript?v=" + WebTransformations.Version + "\"", WebTransformations.ScriptTag, StringComparison.Ordinal);

    [Fact]
    public void ConfigJson_AddsWindowPlugin_KeepsOthers()
    {
        var result = WebTransformations.TransformConfigJson(new TransformPayload
        {
            Contents = "{\"multiserver\":false,\"plugins\":[\"playAccessValidation/plugin\",\"htmlVideoPlayer/plugin\"]}",
        });

        var plugins = JsonNode.Parse(result)!["plugins"]!.AsArray().Select(p => p!.GetValue<string>()).ToList();
        Assert.Equal(["playAccessValidation/plugin", "htmlVideoPlayer/plugin", "PrerollAdsPlugin"], plugins);
        Assert.False(JsonNode.Parse(result)!["multiserver"]!.GetValue<bool>());
    }

    [Fact]
    public void ConfigJson_IsIdempotent()
    {
        var once = WebTransformations.TransformConfigJson(new TransformPayload { Contents = "{\"plugins\":[]}" });
        Assert.Equal(once, WebTransformations.TransformConfigJson(new TransformPayload { Contents = once }));
    }

    [Fact]
    public void ConfigJson_InvalidJson_Unchanged() =>
        Assert.Equal("not json", WebTransformations.TransformConfigJson(new TransformPayload { Contents = "not json" }));

    [Fact]
    public void EmbeddedScripts_Exist()
    {
        var names = typeof(Plugin).Assembly.GetManifestResourceNames();
        Assert.Contains("Jellyfin.Plugin.PrerollAds.Web.client.js", names);
        Assert.Contains("Jellyfin.Plugin.PrerollAds.Web.vendor.vast-client.min.js", names);
    }
}

public class FileTransformationRegistrarTests
{
    // Regression: with "^index\.html$" our transformation was skipped whenever another plugin
    // registered "index.html" (File Transformation runs only one pattern group per file).
    [Fact]
    public void UsesTheSharedFileNameKeys()
    {
        Assert.Equal("index.html", Jellyfin.Plugin.PrerollAds.Injection.FileTransformationRegistrar.IndexPattern);
        Assert.Equal("config.json", Jellyfin.Plugin.PrerollAds.Injection.FileTransformationRegistrar.ConfigPattern);
    }
}
