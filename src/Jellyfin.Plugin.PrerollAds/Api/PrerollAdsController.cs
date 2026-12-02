using System.Net.Mime;
using System.Security.Claims;
using Jellyfin.Plugin.PrerollAds.Preferences;
using Jellyfin.Plugin.PrerollAds.Services;
using MediaBrowser.Common.Api;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.PrerollAds.Api;

/// <summary>
/// Pre-roll ads API. The user is always taken from the access token, never from the request,
/// so a user can only read and change their own preference.
/// </summary>
[ApiController]
[Route("PrerollAds")]
[Authorize]
[Produces(MediaTypeNames.Application.Json)]
public class PrerollAdsController : ControllerBase
{
    /// <summary>Claim holding the user id in Jellyfin access tokens.</summary>
    internal const string UserIdClaim = "Jellyfin-UserId";

    private readonly AdService _adService;
    private readonly IUserPreferenceStore _preferences;
    private readonly IUserManager _userManager;

    public PrerollAdsController(AdService adService, IUserPreferenceStore preferences, IUserManager userManager)
    {
        _adService = adService;
        _preferences = preferences;
        _userManager = userManager;
    }

    /// <summary>
    /// Should the current user see an ad before this item?
    /// </summary>
    /// <param name="itemId">The item about to play.</param>
    /// <param name="userInitiated">Whether the user started this playback (false for auto-played next items).</param>
    /// <returns>The decision.</returns>
    [HttpGet("Decision")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public ActionResult<DecisionResponse> GetDecision([FromQuery] Guid itemId, [FromQuery] bool userInitiated = true)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        return _adService.Decide(userId, itemId, userInitiated, ServerBaseUrl());
    }

    /// <summary>
    /// Gets the current user's ad preference.
    /// </summary>
    /// <returns>The preference.</returns>
    [HttpGet("Preference")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public ActionResult<PreferenceResponse> GetPreference()
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        return _adService.GetPreference(userId);
    }

    /// <summary>
    /// Sets the current user's ad preference.
    /// </summary>
    /// <param name="request">The choice.</param>
    /// <returns>The resulting preference.</returns>
    [HttpPost("Preference")]
    [Consumes(MediaTypeNames.Application.Json)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public ActionResult<PreferenceResponse> SetPreference([FromBody] PreferenceRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        return _adService.SetPreference(userId, request.AdsEnabled);
    }

    /// <summary>
    /// Lists every user's explicit choice. Admin only.
    /// </summary>
    /// <returns>The choices.</returns>
    [HttpGet("Preferences")]
    [Authorize(Policy = Policies.RequiresElevation)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<IEnumerable<AdminPreferenceEntry>> GetAllPreferences()
    {
        return _preferences.GetAll()
            .Select(kv => new AdminPreferenceEntry(kv.Key, _userManager.GetUserById(kv.Key)?.Username, kv.Value.AdsEnabled, kv.Value.UpdatedAt))
            .OrderBy(e => e.UserName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    internal static bool TryGetUserId(ClaimsPrincipal principal, out Guid userId)
    {
        var value = principal.Claims.FirstOrDefault(c => c.Type == UserIdClaim)?.Value;
        return Guid.TryParse(value, out userId) && userId != Guid.Empty;
    }

    private bool TryGetUserId(out Guid userId) => TryGetUserId(User, out userId);

    private string ServerBaseUrl() => $"{Request.Scheme}://{Request.Host}{Request.PathBase}";
}
