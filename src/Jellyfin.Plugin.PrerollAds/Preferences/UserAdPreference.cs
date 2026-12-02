namespace Jellyfin.Plugin.PrerollAds.Preferences;

/// <summary>
/// An explicit choice made by a user. Users without an entry follow the admin default.
/// </summary>
/// <param name="AdsEnabled">Whether the user accepts ads.</param>
/// <param name="UpdatedAt">When the choice was made (UTC).</param>
public sealed record UserAdPreference(bool AdsEnabled, DateTimeOffset UpdatedAt);
