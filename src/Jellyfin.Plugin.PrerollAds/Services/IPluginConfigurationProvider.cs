using Jellyfin.Plugin.PrerollAds.Configuration;

namespace Jellyfin.Plugin.PrerollAds.Services;

/// <summary>
/// Gives access to the current plugin configuration (abstracted for tests).
/// </summary>
public interface IPluginConfigurationProvider
{
    /// <summary>Gets the current configuration.</summary>
    PluginConfiguration Configuration { get; }
}

/// <inheritdoc />
public sealed class PluginConfigurationProvider : IPluginConfigurationProvider
{
    /// <inheritdoc />
    public PluginConfiguration Configuration => Plugin.Instance?.Configuration ?? new PluginConfiguration();
}
