using System.Text.Json.Nodes;

namespace Jellyfin.Plugin.PrerollAds.Injection;

/// <summary>
/// Payload File Transformation passes to callbacks (deserialized by name: "contents").
/// </summary>
public class TransformPayload
{
    /// <summary>Gets or sets the current file contents.</summary>
    public string Contents { get; set; } = string.Empty;
}

/// <summary>
/// Pure transformations applied to jellyfin-web files. Called by File Transformation via reflection.
/// </summary>
public static class WebTransformations
{
    /// <summary>
    /// Name of the global the client script defines. jellyfin-web's pluginManager loads
    /// <c>window[name]</c> for every entry of <c>config.json</c> "plugins" that exists on window.
    /// </summary>
    public const string WindowPluginName = "PrerollAdsPlugin";

    /// <summary>Marker used to make the index.html transformation idempotent.</summary>
    internal const string ScriptMarker = "data-preroll-ads";

    /// <summary>Plugin version, used to bust browser caches on update.</summary>
    internal static readonly string Version = typeof(WebTransformations).Assembly.GetName().Version?.ToString() ?? "0";

    /// <summary>
    /// Gets the script tag injected in index.html. Relative to /web/ so it works with a base URL.
    /// Not deferred: it must run before the (deferred) jellyfin-web bundle loads plugins.
    /// The version in the URL makes browsers fetch the new script after each plugin update.
    /// </summary>
    internal static string ScriptTag => "<script " + ScriptMarker + " src=\"../PrerollAds/ClientScript?v=" + Version + "\"></script>";

    /// <summary>
    /// Adds the client script to index.html.
    /// </summary>
    /// <param name="payload">The file.</param>
    /// <returns>The new contents.</returns>
    public static string TransformIndexHtml(TransformPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        var html = payload.Contents;
        if (html.Contains(ScriptMarker, StringComparison.Ordinal))
        {
            return html;
        }

        var head = html.IndexOf("</head>", StringComparison.OrdinalIgnoreCase);
        return head < 0 ? html : html.Insert(head, ScriptTag);
    }

    /// <summary>
    /// Registers the client plugin in config.json so jellyfin-web loads it like a built-in plugin.
    /// </summary>
    /// <param name="payload">The file.</param>
    /// <returns>The new contents (unchanged if it is not valid JSON).</returns>
    public static string TransformConfigJson(TransformPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        try
        {
            if (JsonNode.Parse(payload.Contents) is not JsonObject root)
            {
                return payload.Contents;
            }

            if (root["plugins"] is not JsonArray plugins)
            {
                plugins = [];
                root["plugins"] = plugins;
            }

            if (plugins.Any(p => p?.GetValueKind() == System.Text.Json.JsonValueKind.String && p.GetValue<string>() == WindowPluginName))
            {
                return payload.Contents;
            }

            plugins.Add(WindowPluginName);
            return root.ToJsonString();
        }
        catch (System.Text.Json.JsonException)
        {
            return payload.Contents;
        }
    }
}
