namespace Jellyfin.Plugin.PrerollAds.Injection;

/// <summary>
/// Whether the client script could be registered with File Transformation (shown on the admin page).
/// </summary>
public sealed class InjectionState
{
    /// <summary>Gets or sets a value indicating whether the transformations are registered.</summary>
    public bool FileTransformationRegistered { get; set; }

    /// <summary>Gets or sets a human-readable reason when registration failed.</summary>
    public string? Error { get; set; }
}
