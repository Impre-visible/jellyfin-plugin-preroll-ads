using System.Reflection;
using System.Runtime.Loader;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.PrerollAds.Injection;

/// <summary>
/// Registers the jellyfin-web transformations with the File Transformation plugin at startup.
/// File Transformation lives in another load context, so it is called by reflection as its README describes.
/// </summary>
public sealed class FileTransformationRegistrar : IHostedService
{
    internal static readonly Guid IndexTransformId = Guid.Parse("8d3f0a41-5b8e-4c55-9f0e-2a1c7d6b9e01");
    internal static readonly Guid ConfigTransformId = Guid.Parse("8d3f0a41-5b8e-4c55-9f0e-2a1c7d6b9e02");

    /// <summary>
    /// File Transformation groups transformations by the exact pattern string and runs a single group per
    /// file: the key equal to the file name if any, else the first regex that matches. Other plugins
    /// (Jellyfin Enhanced, Home Sections...) register "index.html", so any other spelling such as
    /// "^index\.html$" is silently skipped as soon as one of them is installed. Use the shared keys.
    /// </summary>
    internal const string IndexPattern = "index.html";

    /// <summary>Shared key for config.json, see <see cref="IndexPattern"/>.</summary>
    internal const string ConfigPattern = "config.json";

    private readonly ILogger<FileTransformationRegistrar> _logger;
    private readonly InjectionState _state;

    public FileTransformationRegistrar(ILogger<FileTransformationRegistrar> logger, InjectionState state)
    {
        _logger = logger;
        _state = state;
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            Register();
        }
#pragma warning disable CA1031 // Never let ad injection break server startup.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            _state.Error = "Registration with File Transformation failed: " + ex.Message;
            _logger.LogError(ex, "Pre-roll Ads: registering with File Transformation failed. Ads will not be shown in jellyfin-web. See the README for manual injection");
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private void Register()
    {
        var ftAssembly = AssemblyLoadContext.All
            .SelectMany(c => c.Assemblies)
            .FirstOrDefault(a => a.FullName?.Contains(".FileTransformation", StringComparison.Ordinal) ?? false);
        var pluginInterface = ftAssembly?.GetType("Jellyfin.Plugin.FileTransformation.PluginInterface");
        var registerMethod = pluginInterface?.GetMethod("RegisterTransformation");
        if (registerMethod is null)
        {
            _state.Error = "File Transformation plugin not found";
            _logger.LogWarning(
                "Pre-roll Ads: the File Transformation plugin is not installed, so the ad script cannot be injected into jellyfin-web "
                + "and NO ADS WILL BE SHOWN. Install File Transformation from https://www.iamparadox.dev/jellyfin/plugins/manifest.json "
                + "or inject the script manually (see the plugin README)");
            return;
        }

        // RegisterTransformation takes a Newtonsoft JObject from File Transformation's own load context:
        // build it with that JObject type rather than referencing Newtonsoft ourselves.
        var jObjectType = registerMethod.GetParameters()[0].ParameterType;
        var parse = jObjectType.GetMethod("Parse", BindingFlags.Public | BindingFlags.Static, [typeof(string)])
            ?? throw new InvalidOperationException("Unexpected File Transformation API: JObject.Parse not found");

        var assemblyName = typeof(WebTransformations).Assembly.FullName;
        var className = typeof(WebTransformations).FullName;
        foreach (var (id, pattern, method) in new[]
        {
            (IndexTransformId, IndexPattern, nameof(WebTransformations.TransformIndexHtml)),
            (ConfigTransformId, ConfigPattern, nameof(WebTransformations.TransformConfigJson)),
        })
        {
            var json = System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["id"] = id,
                ["fileNamePattern"] = pattern,
                ["callbackAssembly"] = assemblyName,
                ["callbackClass"] = className,
                ["callbackMethod"] = method,
            });
            registerMethod.Invoke(null, [parse.Invoke(null, [json])]);
        }

        _state.FileTransformationRegistered = true;
        _state.Error = null;
        _logger.LogInformation("Pre-roll Ads: client script registered with File Transformation");
    }
}
