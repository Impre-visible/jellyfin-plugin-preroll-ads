# Pre-roll Ads for Jellyfin

Plays a video pre-roll ad before movies and episodes in Jellyfin, from **any VAST tag**: Google Ad Manager,
another ad server, or a static VAST file you host for a direct sponsor. **Every user can turn ads off**:
nobody is forced.

- Jellyfin **12.0 and later 12.x** (built against 12.0, .NET 10; tested on 12.0 and 12.4). Requires the [File Transformation](https://github.com/IAmParadox27/jellyfin-plugin-file-transformation) plugin.
- License: GPL-3.0.

> [!WARNING]
> Only use this plugin with content you hold the broadcasting rights to. Ad networks also have their own
> policies about where their ads may run: read them before applying.
> **GDPR / ePrivacy compliance (consent, privacy notice, legal basis for any ad request or tracking) is the
> administrator's responsibility.** The plugin requests non-personalized ads (`npa=1`) by default and, with
> the default opt-in policy, shows nothing to users who have not turned ads on.

## How it works

1. The plugin uses File Transformation to add a small script to jellyfin-web and registers it as a
   jellyfin-web *pre-play interceptor* (the official `preplayintercept` plugin type, via `config.json`).
2. Before an item plays, the script asks the server whether this user should see an ad. If not, playback
   starts with no visible delay.
3. Otherwise a full-screen overlay plays the ad, then the media starts.

**An ad never blocks playback.** No-fill, ad error, load timeout (8 s by default), ad blocker, SDK that
fails to load, server error: in every case the media starts normally.

### Ad engines and waterfall

The admin configures an ordered list of tags. They are tried top to bottom (on no-fill or error the next
one is used) until the load timeout. Each tag uses one of two engines:

| Engine | Use for | Notes |
|---|---|---|
| **Built-in VAST** (default) | Any VAST 2/3/4 tag, static VAST file for a sponsor | Uses the vendored [vast-client](https://github.com/dailymotion/vast-client-js) (MIT), served by your own server: no third-party script, harder for domain-based ad blockers to block. Fires impression/quartile/complete/skip/click/error tracking. Linear progressive MP4/WebM only (no VPAID). |
| **Google IMA** | Google Ad Manager / networks that require IMA | Loads the IMA HTML5 SDK from `imasdk.googleapis.com` (Google receives the viewer's IP even for non-Google tags; often blocked by ad blockers). |

Macros expanded in tag URLs: `[CACHEBUSTING]` (also `[CACHEBUSTER]`, `[TIMESTAMP]`), `[DESCRIPTION_URL]`,
`[NPA]` (square or curly brackets). For Google Ad Manager tags (`/gampad/ads`), empty `correlator=` and
`description_url=` are filled and `npa=1` is appended when non-personalized ads are on.

### How you get paid

The plugin never handles money. Your ad server identifies you through the tag URL (e.g. the network code in
`iu=/12345678/...` for Ad Manager). It counts views through the tracking pixels the player fires and pays you
according to your contract with it. For a direct sponsor, you invoice them yourself; the plugin's stats
(impressions, completed views) help, and the sponsor can add their own impression pixel to the VAST file
(see [`examples/sponsor-vast.xml`](examples/sponsor-vast.xml)). **No API key is needed**: only a tag URL.

## Installation

1. Install **File Transformation**: in Jellyfin, *Dashboard → Plugins → Repositories → +*, add
   `https://www.iamparadox.dev/jellyfin/plugins/manifest.json`, then install *File Transformation* from the catalog.
2. Add this repository the same way:
   `https://raw.githubusercontent.com/Impre-visible/jellyfin-plugin-preroll-ads/main/manifest.json`
   and install *Pre-roll Ads*.
3. Restart Jellyfin. The plugin page shows a green status when the script is injected.
4. Users must reload jellyfin-web (or restart the app) once to get the script.

Manual install: download the zip from [Releases](https://github.com/Impre-visible/jellyfin-plugin-preroll-ads/releases)
and extract `Jellyfin.Plugin.PrerollAds.dll` into `<config>/plugins/PrerollAds/`, then restart.

### Without File Transformation (manual injection)

If File Transformation is not installed, the server logs a warning and no ads are shown. You can inject the
script yourself in the jellyfin-web folder served by your server (redo it after each Jellyfin update):

1. In `index.html`, add before `</head>` (not `defer`, it must run before the main bundle):
   ```html
   <script data-preroll-ads src="../PrerollAds/ClientScript"></script>
   ```
2. In `config.json`, add `"PrerollAdsPlugin"` at the end of the `"plugins"` array.

## Configuration (admin)

*Dashboard → Plugins → Pre-roll Ads*:

| Setting | Default |
|---|---|
| Enable pre-roll ads (master switch) | off |
| Default for users who have not chosen: **opt-in** (ads off until the user turns them on) or opt-out | opt-in |
| Ad tags: name, URL, engine, enabled, order (waterfall) | none |
| Frequency: before every item (including auto-played next episodes) / **once per playback started by the user** (no ad before auto-played next episodes) / at most once every X minutes | once per user-started playback |
| Minimum media duration (no ad before shorter items or items with unknown duration) | 10 min |
| Media types: movies, episodes | both |
| Ad load timeout | 8 s |
| Non-personalized ads (`npa=1`) | on |
| `description_url` | server URL seen by the client |
| Users exempted by the admin | none |
| Banner on the ad explaining that it supports the server, with optional custom text | on, default text |

The page also lists every user's explicit choice and shows 30 days of anonymous stats: impressions, completed,
skipped, errors (including no-fill), timeouts, opt-outs from the ad overlay, and number of users with ads off.
Stats contain no user ids.

## Per-user choice

- **Settings → Ads**: a switch "Show ads before movies and episodes", with a short note that ads help fund the server.
- **On the ad**: a discreet but visible "Don't show ads anymore" button saves the choice, stops the ad and
  starts the media immediately.
- The choice is stored **on the server, per user** (`<config>/plugins/configurations/PrerollAds/preferences.json`),
  not in the browser, so it follows the user on every device. It is deleted when the user is deleted.
- A user can only read and change their own choice: the API always takes the user from the access token.

## Languages

Everything users see (ad overlay, support banner, "Don't show ads anymore", settings section, messages) is in
**English and French** and follows each user's Jellyfin display language. Other languages fall back to English;
adding one is a matter of adding a block to `STRINGS` in `Web/client.js`. A custom banner text set by the admin
is shown as written. The admin page is in English.

## Supported clients

| Client | Ads |
|---|---|
| jellyfin-web in a browser | yes |
| Jellyfin Media Player / Jellyfin Desktop | yes |
| Jellyfin Android (mobile app, uses jellyfin-web in a WebView) | yes |
| Android TV, Swiftfin (iOS/tvOS), Roku, Infuse, Kodi, Findroid, other native clients | **no**: they do not run jellyfin-web, so their users see no ads |

Other limits:
- Ad blockers may block ad requests or the IMA SDK: the media then starts normally (counted as error/timeout).
  With the built-in engine a blocked tag fails within a second; with IMA it can take up to the load timeout.
- Cast / remote-controlled sessions are not covered (the interceptor only runs for local playback).
- Once-per-session and "every X minutes" state is kept in memory and resets when the server restarts.
- The settings section is added to jellyfin-web's settings page by DOM injection; a future jellyfin-web
  redesign of that page may need an update of the plugin.

## API

All endpoints are under `/PrerollAds` and require a Jellyfin access token unless noted.

| Endpoint | Who | Purpose |
|---|---|---|
| `GET Decision?itemId=&userInitiated=` | user | Should the current user see an ad before this item; returns the tag waterfall with macros expanded (no admin-only data) |
| `GET Preference` / `POST Preference` `{ "AdsEnabled": bool }` | user | Current user's choice (only their own) |
| `POST Events` `{ "Type": "Impression"\|"Complete"\|"Skip"\|"Error"\|"Timeout"\|"OptOut", "TagId": "..." }` | user | Stats (rate-limited per user) |
| `GET Preferences` | admin | Every user's explicit choice |
| `GET Stats?days=30` | admin | Daily anonymous stats |
| `GET Status` | admin | Injection status, version |
| `GET ClientScript`, `GET VastClient` | anonymous | Client script and vendored vast-client |

## Development

```bash
dotnet test                       # unit + endpoint security tests
cd dev && ./setup.sh && docker compose up -d   # Jellyfin 12.4 + File Transformation + plugin
cd dev/e2e && node e2e.js         # end-to-end test in the real jellyfin-web
cd dev/client-harness && npm test # client script tests against a fake jellyfin-web
```

See [`dev/README.md`](dev/README.md) for details and Google IMA sample tags.

### Versioning and releases

Versions are **CalVer**: `YYYY.M.D.N` (e.g. `2026.12.2.0`, then `2026.12.2.1` for a second release the same day).
Compatibility with Jellyfin is given by `targetAbi` in `manifest.json` (currently `12.0.0.0`: every 12.x), not by
the version number.

To release, either run the **Release** workflow from the Actions tab (uses today's date, UTC) or push a tag
`vYYYY.M.D` / `vYYYY.M.D.N`. The workflow tests, builds, publishes the GitHub release with the zip and adds the
version to `manifest.json` on the default branch. Local builds report `0.0.0.0`.

Ideas for later: header bidding (Prebid.js), ad pods, VMAP, companion banners.

## License

GPL-3.0. Bundles [@dailymotion/vast-client](https://github.com/dailymotion/vast-client-js) 6.5.0 (MIT,
see `src/Jellyfin.Plugin.PrerollAds/Web/vendor/`).
