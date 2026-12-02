using System.Globalization;
using System.Net.Mime;
using System.Security.Claims;
using Jellyfin.Plugin.PrerollAds.Injection;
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

    /// <summary>Replaced by the plugin version when serving the client script.</summary>
    internal const string ClientVersionPlaceholder = "__PREROLLADS_VERSION__";

    private readonly AdService _adService;
    private readonly IUserPreferenceStore _preferences;
    private readonly IUserManager _userManager;
    private readonly InjectionState _injection;

    public PrerollAdsController(AdService adService, IUserPreferenceStore preferences, IUserManager userManager, InjectionState injection)
    {
        _adService = adService;
        _preferences = preferences;
        _userManager = userManager;
        _injection = injection;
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

    /// <summary>
    /// Reports an ad event (impression, complete, skip, error, timeout, opt-out).
    /// </summary>
    /// <param name="request">The event.</param>
    /// <returns>No content; 429 when rate-limited.</returns>
    [HttpPost("Events")]
    [Consumes(MediaTypeNames.Application.Json)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public ActionResult PostEvent([FromBody] AdEventRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        return _adService.RecordEvent(userId, request.Type, request.TagId, request.Reason)
            ? NoContent()
            : StatusCode(StatusCodes.Status429TooManyRequests);
    }

    /// <summary>
    /// Gets daily stats. Admin only. Contains no personal data.
    /// </summary>
    /// <param name="days">Number of days (1-366, default 30).</param>
    /// <returns>The days, oldest first.</returns>
    [HttpGet("Stats")]
    [Authorize(Policy = Policies.RequiresElevation)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<IEnumerable<StatsDay>> GetStats([FromQuery] int days = 30)
    {
        return _adService.GetStats(days)
            .Select(kv => new StatsDay(kv.Key.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), kv.Value))
            .ToList();
    }

    /// <summary>
    /// The client script injected in jellyfin-web. Anonymous: it is loaded before login and holds no data.
    /// </summary>
    /// <returns>The script.</returns>
    [HttpGet("ClientScript")]
    [AllowAnonymous]
    [Produces("text/javascript")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult GetClientScript()
    {
        using var reader = new StreamReader(OpenResource("Web.client.js"));
        var script = reader.ReadToEnd().Replace(ClientVersionPlaceholder, WebTransformations.Version, StringComparison.Ordinal);
        Response.Headers.CacheControl = "public, max-age=3600";
        return Content(script, "text/javascript; charset=utf-8");
    }

    /// <summary>
    /// The vendored vast-client ES module (MIT), loaded on demand by the client script.
    /// </summary>
    /// <returns>The script.</returns>
    [HttpGet("VastClient")]
    [AllowAnonymous]
    [Produces("text/javascript")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult GetVastClientScript() => EmbeddedScript("Web.vendor.vast-client.min.js");

    /// <summary>
    /// Plugin health for the admin page. Admin only.
    /// </summary>
    /// <returns>The status.</returns>
    [HttpGet("Status")]
    [Authorize(Policy = Policies.RequiresElevation)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<StatusResponse> GetStatus() =>
        new StatusResponse(_injection.FileTransformationRegistered, _injection.Error, typeof(Plugin).Assembly.GetName().Version?.ToString() ?? "unknown");

    internal static bool TryGetUserId(ClaimsPrincipal principal, out Guid userId)
    {
        var value = principal.Claims.FirstOrDefault(c => c.Type == UserIdClaim)?.Value;
        return Guid.TryParse(value, out userId) && userId != Guid.Empty;
    }

    private bool TryGetUserId(out Guid userId) => TryGetUserId(User, out userId);

    private static Stream OpenResource(string resource) =>
        typeof(PrerollAdsController).Assembly.GetManifestResourceStream(typeof(Plugin).Namespace + "." + resource)
            ?? throw new InvalidOperationException("Missing embedded resource " + resource);

    private FileStreamResult EmbeddedScript(string resource)
    {
        Response.Headers.CacheControl = "public, max-age=3600";
        return File(OpenResource(resource), "text/javascript; charset=utf-8");
    }

    private string ServerBaseUrl() => $"{Request.Scheme}://{Request.Host}{Request.PathBase}";
}
