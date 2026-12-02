# Client harness

Runs `client.js` in Chromium against a fake jellyfin-web (fake `pluginManager` deps and API client)
and checks the behaviour that matters: the ad never blocks playback.

```bash
cd dev/client-harness
npm install && npx playwright install chromium   # skip if Playwright is already available
npm run make-ad                                  # needs ffmpeg, writes ad.webm
npm run serve &                                  # http://localhost:8097
npm test                                         # or: npm run test:offline (skips Google sample tags)
```

Covered: no-ad path, full VAST ad + tracking pixels, skip offset, waterfall (no-fill then next tag),
load timeout, unreachable tag, decision API error/hang, opt-out button (during ad and during loading),
user-initiated flag, preferences section, and Google IMA sample tags through both engines.
