# Development stack

Jellyfin 12.4 + File Transformation 3.0.3 + this plugin built from source, with an 11-minute test movie.

```bash
cd dev
./setup.sh            # needs dotnet 10 SDK, curl, unzip, ffmpeg
docker compose up -d  # http://localhost:8096
```

After changing code: `./setup.sh && docker compose restart`.

## End-to-end test

`e2e/e2e.js` runs the startup wizard, creates an `admin` and a `viewer` user and a Movies library,
configures the plugin with Google's IMA sample VAST tag, then drives the real jellyfin-web in Chromium:
ad shown before the movie, movie starts after the ad, opt-out button, no overlay once opted out,
Ads section in the user settings, ad blocker (media still starts), stats, and API access rules.

```bash
cd dev/e2e
npm install && npx playwright install chromium
node e2e.js                       # or ENGINE=Ima node e2e.js, VAST_URL=https://... node e2e.js
```

## Manual testing with Google IMA sample tags

Paste one of these in the admin page (Dashboard → Plugins → Pre-roll Ads) as a tag URL
(full list: https://developers.google.com/interactive-media-ads/docs/sdks/html5/client-side/tags):

| Case | Tag |
|---|---|
| Single linear (10 s) | `https://pubads.g.doubleclick.net/gampad/ads?iu=/21775744923/external/single_ad_samples&sz=640x480&cust_params=sample_ct%3Dlinear&ciu_szs=300x250%2C728x90&gdfp_req=1&output=vast&unviewed_position_start=1&env=vp&impl=s&correlator=` |
| Skippable linear | `https://pubads.g.doubleclick.net/gampad/ads?iu=/21775744923/external/single_ad_samples&sz=640x480&cust_params=sample_ct%3Dskippablelinear&ciu_szs=300x250%2C728x90&gdfp_req=1&output=vast&unviewed_position_start=1&env=vp&impl=s&correlator=` |
| No-fill (waterfall test) | `https://example.com/does-not-exist.xml` placed before a working tag |

Try both engines (built-in VAST and Google IMA), an ad blocker (the media must still start), and the
"Don't show ads anymore" button.
