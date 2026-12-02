using Jellyfin.Data.Events.Users;
using Jellyfin.Plugin.PrerollAds.Decision;
using Jellyfin.Plugin.PrerollAds.Injection;
using Jellyfin.Plugin.PrerollAds.Preferences;
using Jellyfin.Plugin.PrerollAds.Services;
using Jellyfin.Plugin.PrerollAds.Stats;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Events;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.PrerollAds;

/// <summary>
/// Registers the plugin services in the server container.
/// </summary>
public class PluginServiceRegistrator : IPluginServiceRegistrator
{
    /// <summary>Folder (under the plugin configurations folder) holding the plugin data files.</summary>
    internal const string DataFolderName = "PrerollAds";

    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.TryAddSingleton(TimeProvider.System);
        serviceCollection.AddSingleton<IPluginConfigurationProvider, PluginConfigurationProvider>();
        serviceCollection.AddSingleton<IAdFrequencyTracker, InMemoryAdFrequencyTracker>();
        serviceCollection.AddSingleton<IMediaInfoResolver, JellyfinMediaInfoResolver>();
        serviceCollection.AddSingleton<IUserPreferenceStore>(sp => new JsonUserPreferenceStore(
            Path.Combine(sp.GetRequiredService<IApplicationPaths>().PluginConfigurationsPath, DataFolderName, "preferences.json"),
            sp.GetRequiredService<ILogger<JsonUserPreferenceStore>>(),
            sp.GetRequiredService<TimeProvider>()));
        serviceCollection.AddSingleton<IStatsStore>(sp => new JsonStatsStore(
            Path.Combine(sp.GetRequiredService<IApplicationPaths>().PluginConfigurationsPath, DataFolderName, "stats.json"),
            sp.GetRequiredService<ILogger<JsonStatsStore>>()));
        serviceCollection.AddSingleton<AdService>();
        serviceCollection.AddSingleton<InjectionState>();
        serviceCollection.AddHostedService<FileTransformationRegistrar>();
        serviceCollection.AddScoped<IEventConsumer<UserDeletedEventArgs>, UserDeletedConsumer>();
    }
}
