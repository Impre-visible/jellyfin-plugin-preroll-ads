namespace Jellyfin.Plugin.PrerollAds.Preferences;

/// <summary>
/// Server-side storage of per-user ad preferences, so the choice follows the user across devices.
/// </summary>
public interface IUserPreferenceStore
{
    /// <summary>
    /// Gets the explicit choice of a user, or null when they never chose.
    /// </summary>
    /// <param name="userId">The user id.</param>
    /// <returns>The preference or null.</returns>
    UserAdPreference? Get(Guid userId);

    /// <summary>
    /// Records the choice of a user.
    /// </summary>
    /// <param name="userId">The user id.</param>
    /// <param name="adsEnabled">Whether ads are accepted.</param>
    /// <returns>The stored preference.</returns>
    UserAdPreference Set(Guid userId, bool adsEnabled);

    /// <summary>
    /// Forgets the choice of a user (e.g. when the user is deleted).
    /// </summary>
    /// <param name="userId">The user id.</param>
    void Remove(Guid userId);

    /// <summary>
    /// Gets every explicit choice, for the admin page.
    /// </summary>
    /// <returns>A snapshot keyed by user id.</returns>
    IReadOnlyDictionary<Guid, UserAdPreference> GetAll();
}
