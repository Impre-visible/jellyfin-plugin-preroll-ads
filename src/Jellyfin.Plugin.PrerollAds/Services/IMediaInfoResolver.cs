using Jellyfin.Plugin.PrerollAds.Decision;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.PrerollAds.Services;

/// <summary>
/// What the decision needs to know about an item.
/// </summary>
/// <param name="Kind">The media kind.</param>
/// <param name="RunTime">The runtime, if known.</param>
public sealed record MediaInfo(MediaKind Kind, TimeSpan? RunTime);

/// <summary>
/// Resolves an item for a given user (abstracted for tests).
/// </summary>
public interface IMediaInfoResolver
{
    /// <summary>
    /// Resolves an item, or returns null when it does not exist or the user cannot see it.
    /// </summary>
    /// <param name="itemId">The item id.</param>
    /// <param name="userId">The user id.</param>
    /// <returns>The info or null.</returns>
    MediaInfo? Resolve(Guid itemId, Guid userId);
}

/// <inheritdoc />
public sealed class JellyfinMediaInfoResolver : IMediaInfoResolver
{
    private readonly ILibraryManager _libraryManager;
    private readonly IUserManager _userManager;

    public JellyfinMediaInfoResolver(ILibraryManager libraryManager, IUserManager userManager)
    {
        _libraryManager = libraryManager;
        _userManager = userManager;
    }

    /// <inheritdoc />
    public MediaInfo? Resolve(Guid itemId, Guid userId)
    {
        var user = _userManager.GetUserById(userId);
        var item = user is null ? null : _libraryManager.GetItemById(itemId);
        if (user is null || item is null || !item.IsVisible(user))
        {
            return null;
        }

        var kind = item switch
        {
            Movie => MediaKind.Movie,
            Episode => MediaKind.Episode,
            _ => MediaKind.Other,
        };
        TimeSpan? runtime = item.RunTimeTicks is > 0 ? TimeSpan.FromTicks(item.RunTimeTicks.Value) : null;
        return new MediaInfo(kind, runtime);
    }
}
