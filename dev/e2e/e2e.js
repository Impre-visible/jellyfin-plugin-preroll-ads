// End-to-end test against the dev stack (docker compose up -d in ../).
// Bootstraps Jellyfin (wizard, users, library), configures the plugin with a VAST tag,
// then plays the test movie in the real jellyfin-web and checks the pre-roll behaviour.
//   node e2e.js                 # uses Google's IMA sample VAST tag (needs internet)
//   VAST_URL=... node e2e.js    # any other tag
const { chromium } = require('playwright');
const BASE = process.env.JELLYFIN_URL || 'http://localhost:8096';
const PLUGIN = '37cf3d99-c8ea-4c61-8cf1-b0f3b68725fd';
const ENGINE = process.env.ENGINE || 'Vast'; // or 'Ima'
const VAST_URL = process.env.VAST_URL || 'https://pubads.g.doubleclick.net/gampad/ads?iu=/21775744923/external/single_ad_samples&sz=640x480&cust_params=sample_ct%3Dlinear&ciu_szs=300x250%2C728x90&gdfp_req=1&output=vast&unviewed_position_start=1&env=vp&impl=s&correlator=';
const ADMIN = { Name: 'admin', Password: 'admin-dev-password' };
const VIEWER = { Name: 'viewer', Password: 'viewer-dev-password' };
const AUTH = 'MediaBrowser Client="e2e", Device="e2e", DeviceId="e2e-script", Version="1.0"';

let failures = 0;
const check = (name, cond, info) => { console.log((cond ? 'PASS ' : 'FAIL ') + name + (cond ? '' : '  ' + JSON.stringify(info))); if (!cond) failures++; };

async function api(path, { method = 'GET', body, token } = {}) {
  const res = await fetch(BASE + path, {
    method,
    headers: { 'Content-Type': 'application/json', Authorization: AUTH + (token ? `, Token="${token}"` : '') },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  const text = await res.text();
  return { status: res.status, json: text ? (() => { try { return JSON.parse(text); } catch { return text; } })() : null };
}

async function login(user) {
  const r = await api('/Users/AuthenticateByName', { method: 'POST', body: { Username: user.Name, Pw: user.Password } });
  if (r.status !== 200) throw new Error('login failed for ' + user.Name + ': ' + r.status);
  return { token: r.json.AccessToken, id: r.json.User.Id };
}

async function bootstrap() {
  const info = await api('/System/Info/Public');
  if (!info.json.StartupWizardCompleted) {
    await api('/Startup/Configuration', { method: 'POST', body: { UICulture: 'fr', MetadataCountryCode: 'FR', PreferredMetadataLanguage: 'fr' } });
    await api('/Startup/User');
    await api('/Startup/User', { method: 'POST', body: ADMIN });
    await api('/Startup/RemoteAccess', { method: 'POST', body: { EnableRemoteAccess: true } });
    await api('/Startup/Complete', { method: 'POST' });
  }
  const admin = await login(ADMIN);
  // Fresh viewer on every run; deleting the old one must also drop its ad preference.
  const users = (await api('/Users', { token: admin.token })).json;
  const old = users.find(u => u.Name === VIEWER.Name);
  if (old) {
    await api('/Users/' + old.Id, { method: 'DELETE', token: admin.token });
    const prefs = (await api('/PrerollAds/Preferences', { token: admin.token })).json;
    check('deleted user preference removed', !prefs.some(p => p.UserId.replace(/-/g, '') === old.Id.replace(/-/g, '')), prefs);
  }
  await api('/Users/New', { method: 'POST', token: admin.token, body: VIEWER });
  const libs = (await api('/Library/VirtualFolders', { token: admin.token })).json;
  if (!libs.some(l => l.Name === 'Movies')) {
    await api('/Library/VirtualFolders?name=Movies&collectionType=movies&refreshLibrary=true', {
      method: 'POST', token: admin.token, body: { LibraryOptions: { PathInfos: [{ Path: '/media/movies' }] } },
    });
  }
  // Wait for the scan to find the movie.
  for (let i = 0; i < 60; i++) {
    const items = (await api('/Items?Recursive=true&IncludeItemTypes=Movie', { token: admin.token })).json;
    if (items.Items && items.Items.length && items.Items[0].RunTimeTicks) return { admin, movie: items.Items[0] };
    await new Promise(r => setTimeout(r, 1000));
  }
  throw new Error('movie not scanned');
}

(async () => {
  const { admin, movie } = await bootstrap();
  const viewer = await login(VIEWER);
  console.log('movie', movie.Name, Math.round(movie.RunTimeTicks / 6e8), 'min');

  // Configure the plugin: enabled, opt-in default, one VAST tag.
  const cfg = (await api(`/Plugins/${PLUGIN}/Configuration`, { token: admin.token })).json;
  Object.assign(cfg, {
    Enabled: true, DefaultPolicy: 'OptIn', FrequencyMode: 'EveryPlayback', AdLoadTimeoutSeconds: 10,
    AdTags: [{ Id: 'sample', Name: 'Google sample', Url: VAST_URL, Engine: ENGINE, Enabled: true }],
  });
  check('admin saves plugin config', (await api(`/Plugins/${PLUGIN}/Configuration`, { method: 'POST', token: admin.token, body: cfg })).status === 204);
  const indexHtml = await (await fetch(BASE + '/web/index.html')).text();
  check('script injected in index.html', indexHtml.includes('data-preroll-ads'));
  if (indexHtml.includes('data-competitor')) check('...alongside another plugin\'s index.html transformation', true);
  check('status reports injection', (await api('/PrerollAds/Status', { token: admin.token })).json.FileTransformationRegistered === true);

  // ---- API-level checks
  let d = (await api(`/PrerollAds/Decision?itemId=${movie.Id}`, { token: viewer.token })).json;
  check('opt-in default: no ad before choosing', d.ShowAd === false && d.Reason === 'NotOptedIn', d);
  await api('/PrerollAds/Preference', { method: 'POST', token: viewer.token, body: { AdsEnabled: true } });
  d = (await api(`/PrerollAds/Decision?itemId=${movie.Id}`, { token: viewer.token })).json;
  check('after opting in: ad with expanded tag', d.ShowAd === true && d.Tags.length === 1 && /correlator=\d+/.test(d.Tags[0].Url), d);
  check('viewer cannot read stats', (await api('/PrerollAds/Stats', { token: viewer.token })).status === 403);
  check('viewer cannot list preferences', (await api('/PrerollAds/Preferences', { token: viewer.token })).status === 403);
  check('anonymous cannot get decision', (await api(`/PrerollAds/Decision?itemId=${movie.Id}`)).status === 401);
  const adminPref = (await api('/PrerollAds/Preference', { token: admin.token })).json;
  check("viewer's choice does not leak to admin", adminPref.IsExplicit === false && adminPref.AdsEnabled === false, adminPref);

  // ---- Browser: real jellyfin-web
  const browser = await chromium.launch({
    proxy: process.env.HTTPS_PROXY ? { server: process.env.HTTPS_PROXY, bypass: 'localhost' } : undefined,
    args: ['--autoplay-policy=no-user-gesture-required'],
  });
  const LOCALE = process.env.LOCALE || 'en-US';
  const page = await browser.newPage({ viewport: { width: 1280, height: 720 }, locale: LOCALE });
  // IMA loads its bridge iframe with the page's scheme (http here); fetch it over https for
  // environments whose egress only allows https.
  await page.route('http://imasdk.googleapis.com/**', async route => {
    const res = await route.fetch({ url: route.request().url().replace('http:', 'https:') });
    await route.fulfill({ response: res });
  });
  page.on('console', m => { if (m.text().includes('PrerollAds') || process.env.VERBOSE) console.log('  console:', m.text().slice(0, 200)); });

  await page.goto(BASE + '/web/index.html#/login');
  await page.waitForSelector('#txtManualName, .manualLoginForm input', { timeout: 30000 }).catch(() => {});
  const manual = page.locator('.btnManual');
  if (await manual.isVisible().catch(() => false)) await manual.click();
  await page.fill('#txtManualName', VIEWER.Name);
  await page.fill('#txtManualPassword', VIEWER.Password);
  await page.click('.manualLoginForm button[type=submit]');
  await page.waitForURL(/#\/home/, { timeout: 30000 });

  const pluginLoaded = await page.evaluate(() => typeof window.PrerollAdsPlugin === 'function');
  check('client script loaded in jellyfin-web', pluginLoaded);

  // Play the movie from its details page.
  await page.goto(BASE + `/web/index.html#/details?id=${movie.Id}&serverId=${movie.ServerId}`);
  const playBtn = page.locator('.btnPlay:visible, .btnResume:visible').first();
  await playBtn.waitFor({ timeout: 30000 });
  await playBtn.click();

  const overlay = await page.waitForSelector('.prerollads-overlay', { timeout: 10000 }).then(() => true, () => false);
  check('ad overlay shown before the movie', overlay);
  const adStarted = await page.waitForSelector(ENGINE === 'Ima' ? '.prerollads-overlay .prerollads-spinner.prerollads-hidden' : '.prerollads-badge:not(.prerollads-hidden)', { state: 'attached', timeout: 15000 }).then(() => true, () => false);
  check('ad starts playing', adStarted);
  if (adStarted) await page.screenshot({ path: 'e2e-ad.png' });
  const banner = await page.evaluate(() => {
    const root = document.querySelector('prerollads-overlay').shadowRoot;
    const el = root.querySelector('.prerollads-support');
    return { visible: !el.classList.contains('prerollads-hidden'), text: el.textContent, optOut: root.querySelector('.prerollads-optout').textContent };
  });
  const fr = LOCALE.startsWith('fr');
  check('support banner shown in the user\'s language', banner.visible && banner.text.startsWith(fr ? 'Cette publicité aide' : 'This ad helps')
    && banner.optOut === (fr ? 'Ne plus afficher de publicités' : "Don't show ads anymore"), banner);
  const movieVideoDuringAd = await page.evaluate(() => [...document.querySelectorAll('video.htmlvideoplayer')].some(v => !v.paused && v.currentTime > 0));
  check('movie not playing during the ad', !movieVideoDuringAd);

  // Let the 10 s sample ad finish, then the movie must start.
  await page.waitForSelector('.prerollads-overlay', { state: 'detached', timeout: 30000 });
  const moviePlaying = await page.waitForFunction(() => [...document.querySelectorAll('video.htmlvideoplayer')].some(v => !v.paused && v.currentTime > 0.5), null, { timeout: 30000 }).then(() => true, () => false);
  check('movie plays after the ad', moviePlaying);
  if (moviePlaying) await page.screenshot({ path: 'e2e-movie.png' });

  // Leave the page during the ad: overlay gone, playback cancelled (nothing left playing or paused).
  await page.goto(BASE + `/web/index.html#/details?id=${movie.Id}&serverId=${movie.ServerId}`);
  await page.waitForTimeout(1500);
  await page.locator('.btnPlay:visible, .btnResume:visible').first().click();
  await page.waitForSelector('.prerollads-overlay', { timeout: 10000 });
  await page.waitForTimeout(2500);
  await page.goto(BASE + '/web/index.html#/home');
  await page.waitForTimeout(3000);
  const leftState = await page.evaluate(() => ({
    overlay: !!document.querySelector('prerollads-overlay'),
    playing: [...document.querySelectorAll('video.htmlvideoplayer')].some(v => !v.paused),
  }));
  check('leaving during the ad: overlay removed, nothing playing', !leftState.overlay && !leftState.playing, leftState);

  // Stop playback, play again and use the opt-out button.
  await page.goto(BASE + `/web/index.html#/details?id=${movie.Id}&serverId=${movie.ServerId}`);
  await page.waitForTimeout(1500);
  await page.locator('.btnPlay:visible, .btnResume:visible').first().click();
  await page.waitForSelector('.prerollads-optout', { timeout: 10000 });
  await page.click('.prerollads-optout');
  const afterOptOut = await page.waitForFunction(() => !document.querySelector('.prerollads-overlay') && [...document.querySelectorAll('video.htmlvideoplayer')].some(v => !v.paused && v.currentTime > 0.2), null, { timeout: 20000 }).then(() => true, () => false);
  check('opt-out button: movie starts immediately', afterOptOut);
  const pref = (await api('/PrerollAds/Preference', { token: viewer.token })).json;
  check('opt-out saved server-side', pref.AdsEnabled === false && pref.IsExplicit === true, pref);

  // Third play: no ad, no overlay at all.
  await page.goto(BASE + `/web/index.html#/details?id=${movie.Id}&serverId=${movie.ServerId}`);
  await page.waitForTimeout(1500);
  const t0 = Date.now();
  await page.locator('.btnPlay:visible, .btnResume:visible').first().click();
  const noAdPlay = await page.waitForFunction(() => [...document.querySelectorAll('video.htmlvideoplayer')].some(v => !v.paused && v.currentTime > 0.2), null, { timeout: 20000 }).then(() => true, () => false);
  check('opted out: movie starts without overlay', noAdPlay && !(await page.$('.prerollads-overlay')), { ms: Date.now() - t0 });

  // Settings page section.
  await page.goto(BASE + '/web/index.html#/mypreferencesmenu');
  const section = await page.waitForSelector('[data-prerollads-section]', { timeout: 15000 }).then(() => true, () => false);
  check('Ads section in user settings', section);
  if (section) {
    await page.locator('[data-prerollads-section]').scrollIntoViewIfNeeded();
    await page.screenshot({ path: 'e2e-settings.png' });
    check('toggle reflects opt-out', !(await page.isChecked('[data-prerollads-section] input')));
    await page.click('[data-prerollads-section] label');
    await page.waitForTimeout(800);
    check('toggle turns ads back on server-side', (await api('/PrerollAds/Preference', { token: viewer.token })).json.AdsEnabled === true);
  }

  // Ad blocker: ad hosts unreachable -> the movie still starts (ads were turned back on above).
  await page.route(/doubleclick\.net|googlesyndication\.com|imasdk\.googleapis\.com/, route => route.abort('blockedbyclient'));
  await page.goto(BASE + `/web/index.html#/details?id=${movie.Id}&serverId=${movie.ServerId}`);
  await page.waitForTimeout(1500);
  const tb = Date.now();
  await page.locator('.btnPlay:visible, .btnResume:visible').first().click();
  const blockedPlay = await page.waitForFunction(() => !document.querySelector('.prerollads-overlay') && [...document.querySelectorAll('video.htmlvideoplayer')].some(v => !v.paused && v.currentTime > 0.2), null, { timeout: 20000 }).then(() => true, () => false);
  check('ad blocked: movie still starts', blockedPlay, { ms: Date.now() - tb });
  console.log('  ad-blocked start delay:', Date.now() - tb, 'ms');

  const stats = (await api('/PrerollAds/Stats?days=1', { token: admin.token })).json[0].Stats;
  if (ENGINE === 'Vast') {
    check('blocked ad recorded with reason VastFetch', (stats.ErrorReasons || {}).VastFetch >= 1, stats.ErrorReasons);
  }
  check('stats counted impressions/completes/opt-outs', stats.Impressions >= 1 && stats.Completes >= 1 && stats.OverlayOptOuts >= 1, stats);

  await browser.close();
  console.log(failures ? failures + ' FAILURE(S)' : 'ALL PASSED');
  process.exit(failures ? 1 : 0);
})().catch(e => { console.error(e); process.exit(1); });
