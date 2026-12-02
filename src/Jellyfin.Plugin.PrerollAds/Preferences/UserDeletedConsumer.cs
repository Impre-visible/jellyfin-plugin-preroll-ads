using Jellyfin.Data.Events.Users;
using MediaBrowser.Controller.Events;

namespace Jellyfin.Plugin.PrerollAds.Preferences;

/// <summary>
/// Forgets a user's ad preference when the user is deleted.
/// </summary>
public sealed class UserDeletedConsumer : IEventConsumer<UserDeletedEventArgs>
{
    private readonly IUserPreferenceStore _store;

    public UserDeletedConsumer(IUserPreferenceStore store)
    {
        _store = store;
    }

    /// <inheritdoc />
    public Task OnEvent(UserDeletedEventArgs eventArgs)
    {
        ArgumentNullException.ThrowIfNull(eventArgs);
        _store.Remove(eventArgs.Argument.Id);
        return Task.CompletedTask;
    }
}
