using System.Globalization;

namespace Jellyfin.Plugin.PrerollAds.Decision;

/// <summary>
/// Expands macros in a VAST tag URL.
/// </summary>
/// <remarks>
/// Supported macros (case-insensitive, square or curly brackets):
/// <c>[CACHEBUSTING]</c> / <c>[CACHEBUSTER]</c> / <c>[TIMESTAMP]</c>, <c>[DESCRIPTION_URL]</c>, <c>[NPA]</c>.
/// For Google Ad Manager tags (<c>/gampad/ads</c>), empty <c>correlator</c> and <c>description_url</c>
/// parameters are filled and <c>npa=1</c> is appended when non-personalized ads are requested.
/// </remarks>
public static class VastUrlBuilder
{
    /// <summary>
    /// Expands the macros of a tag URL.
    /// </summary>
    /// <param name="tagUrl">The configured tag URL.</param>
    /// <param name="descriptionUrl">The page describing the content (absolute URL).</param>
    /// <param name="nonPersonalized">Whether to request non-personalized ads.</param>
    /// <param name="cacheBuster">A random number unique to this request.</param>
    /// <returns>The URL ready to request.</returns>
    public static string Build(string tagUrl, string descriptionUrl, bool nonPersonalized, long cacheBuster)
    {
        ArgumentNullException.ThrowIfNull(tagUrl);
        var cb = cacheBuster.ToString(CultureInfo.InvariantCulture);
        var desc = Uri.EscapeDataString(descriptionUrl ?? string.Empty);
        var npa = nonPersonalized ? "1" : "0";

        var url = tagUrl;
        foreach (var name in new[] { "CACHEBUSTING", "CACHEBUSTER", "TIMESTAMP" })
        {
            url = ReplaceMacro(url, name, cb);
        }

        url = ReplaceMacro(url, "DESCRIPTION_URL", desc);
        url = ReplaceMacro(url, "NPA", npa);

        if (url.Contains("/gampad/ads", StringComparison.OrdinalIgnoreCase))
        {
            url = FillEmptyParameter(url, "correlator", cb);
            url = FillEmptyParameter(url, "description_url", desc);
            if (nonPersonalized && !HasParameter(url, "npa"))
            {
                url += (url.Contains('?', StringComparison.Ordinal) ? "&" : "?") + "npa=1";
            }
        }

        return url;
    }

    private static string ReplaceMacro(string url, string name, string value) =>
        url.Replace("[" + name + "]", value, StringComparison.OrdinalIgnoreCase)
           .Replace("{" + name + "}", value, StringComparison.OrdinalIgnoreCase);

    private static bool HasParameter(string url, string name)
    {
        var query = QueryPart(url);
        return query.Split('&').Any(p => p.Split('=')[0].Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    private static string FillEmptyParameter(string url, string name, string value)
    {
        var q = url.IndexOf('?', StringComparison.Ordinal);
        if (q < 0)
        {
            return url;
        }

        var parts = url[(q + 1)..].Split('&');
        for (var i = 0; i < parts.Length; i++)
        {
            if (parts[i].Equals(name, StringComparison.OrdinalIgnoreCase)
                || parts[i].Equals(name + "=", StringComparison.OrdinalIgnoreCase))
            {
                parts[i] = name + "=" + value;
            }
        }

        return url[..(q + 1)] + string.Join('&', parts);
    }

    private static string QueryPart(string url)
    {
        var q = url.IndexOf('?', StringComparison.Ordinal);
        return q < 0 ? string.Empty : url[(q + 1)..];
    }
}
