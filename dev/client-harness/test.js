const { chromium } = require('playwright');
const BASE = 'http://localhost:8097';
const movie = { Id: 'm1', ServerId: 's', Type: 'Movie', MediaType: 'Video' };
const tag = (id, url, engine = 'Vast') => ({ Id: id, Name: id, Engine: engine, Url: url });
const decision = (tags, timeout = 8) => ({ ShowAd: true, Reason: 'ShowAd', TimeoutSeconds: timeout, Tags: tags });
let failures = 0;
function check(name, cond, info) { console.log((cond ? 'PASS ' : 'FAIL ') + name + (cond ? '' : '  ' + JSON.stringify(info))); if (!cond) failures++; }

(async () => {
  const browser = await chromium.launch({ proxy: process.env.HTTPS_PROXY ? { server: process.env.HTTPS_PROXY, bypass: 'localhost' } : undefined });
  const page = await browser.newPage();
  page.on('console', m => { if (process.env.VERBOSE) console.log('  console:', m.text()); });
  page.on('pageerror', e => console.log('  pageerror:', e.message));
  // IMA loads its bridge iframe with the page's scheme; this sandboxed harness runs over http and
  // some egress proxies only allow https, so fetch it over https.
  await page.route('http://imasdk.googleapis.com/**', async route => {
    const res = await route.fetch({ url: route.request().url().replace('http:', 'https:') });
    await route.fulfill({ response: res });
  });
  await page.goto(BASE + '/web/index.html');
  // Pixels are fire-and-forget requests: give the last one a moment to land.
  const tracks = async () => { await new Promise(r => setTimeout(r, 400)); return (await (await fetch(BASE + '/tracklog')).json()); };
  const reset = (d, extra = '') => page.evaluate(([d, extra]) => { window.__decision = d; window.__events = []; window.__posts = []; window.__toasts = []; window.__decisionDelay = 0; eval(extra); }, [d, extra]);
  const overlayCount = () => page.locator('.prerollads-overlay').count();

  check('boot as preplayintercept plugin', JSON.stringify(await page.evaluate(() => window.__boot())) === '["preplayintercept",100]');

  // 1. No ad
  await reset({ ShowAd: false, Reason: 'NotOptedIn', TimeoutSeconds: 8, Tags: [] });
  let r = await page.evaluate(i => window.__intercept(i), movie);
  check('no ad -> resolves immediately', r.ms < 100 && r.events.length === 0, r);

  // 2. Not a movie/episode -> no request at all
  await reset(null, 'window.__decisionUrl = null');
  r = await page.evaluate(() => window.__intercept({ Id: 'a', Type: 'Audio', MediaType: 'Audio' }));
  check('audio -> no decision request', r.ms < 50 && (await page.evaluate(() => window.__decisionUrl)) === null, r);

  // 3. Full VAST ad
  await tracks();
  await reset(decision([tag('local', BASE + '/static/vast.xml')]));
  r = await page.evaluate(i => window.__intercept(i), movie);
  let tr = await tracks();
  check('vast ad plays to end', r.events.join() === 'Impression,Complete' && r.ms > 5500, r);
  check('vast tracking pixels fired', ['impression', 'e=start', 'q1', 'mid', 'q3', 'complete'].every(e => tr.some(x => x.includes(e))), tr);
  check('overlay removed', (await overlayCount()) === 0);

  // 4. Skip
  await reset(decision([tag('local', BASE + '/static/vast.xml')]));
  let p = page.evaluate(i => window.__intercept(i), movie);
  await page.waitForSelector('.prerollads-skip:not(.prerollads-hidden)');
  check('skip button disabled before skipoffset', await page.locator('.prerollads-skip').isDisabled());
  await page.waitForSelector('.prerollads-skip:not([disabled])', { timeout: 5000 });
  await page.click('.prerollads-skip');
  r = await p; tr = await tracks();
  check('skip ends ad early', r.events.join() === 'Impression,Skip' && r.ms < 4500, r);
  check('skip pixel fired', tr.some(x => x.includes('skip')), tr);

  // 5. Waterfall: empty VAST then real
  await reset(decision([tag('empty', BASE + '/static/empty.xml'), tag('local', BASE + '/static/vast.xml')]));
  p = page.evaluate(i => window.__intercept(i), movie);
  await page.waitForSelector('.prerollads-skip:not([disabled])', { timeout: 6000 });
  await page.click('.prerollads-skip');
  r = await p; tr = await tracks();
  check('waterfall: no-fill then next tag', r.events.join() === 'Error,Impression,Skip', r);
  check('no-fill error pixel (303)', tr.some(x => x.includes('nofill') && x.includes('303')), tr);

  // 6. Timeout (tag never answers)
  await reset(decision([tag('slow', BASE + '/slow.xml')], 2));
  r = await page.evaluate(i => window.__intercept(i), movie);
  check('timeout -> media starts after ~2s', r.ms >= 1800 && r.ms < 3000 && r.events.join() === 'Timeout' && (await overlayCount()) === 0, r);

  // 7. Unreachable tag
  await reset(decision([tag('dead', 'http://localhost:1/vast.xml')]));
  r = await page.evaluate(i => window.__intercept(i), movie);
  check('unreachable tag -> resolves fast', r.ms < 2000 && r.events.join() === 'Error', r);

  // 8. Decision API failure / hang
  await reset(null, 'window.__deps.ServerConnections.getApiClient().getJSON = (u) => u.includes("Decision") ? Promise.reject(new Error("500")) : Promise.resolve({})');
  r = await page.evaluate(i => window.__intercept(i), movie);
  check('decision error -> resolves', !r.rejected && r.ms < 100, r);
  await page.reload(); await page.evaluate(() => window.__boot());
  await reset(decision([tag('local', BASE + '/static/vast.xml')]), 'window.__decisionDelay = 10000');
  r = await page.evaluate(i => window.__intercept(i), movie);
  check('decision hang -> resolves after 3s', !r.rejected && r.ms < 3500 && (await overlayCount()) === 0, r);

  // 9. Opt-out button
  await reset(decision([tag('local', BASE + '/static/vast.xml')]));
  p = page.evaluate(i => window.__intercept(i), movie);
  await page.waitForSelector('.prerollads-badge:not(.prerollads-hidden)');
  await page.click('.prerollads-optout');
  r = await p; tr = await tracks();
  const posts = await page.evaluate(() => window.__posts);
  check('opt-out stops ad and starts media', r.ms < 3000 && r.events.join() === 'Impression,OptOut', r);
  check('opt-out saved server-side', JSON.stringify(posts) === JSON.stringify([['/PrerollAds/Preference', { AdsEnabled: false }]]), posts);
  check('opt-out toast', (await page.evaluate(() => window.__toasts.length)) === 1);
  check('closeLinear pixel on opt-out', tr.some(x => x.includes('close')), tr);

  // 10. Opt-out while still loading
  await reset(decision([tag('slow', BASE + '/slow.xml')]));
  p = page.evaluate(i => window.__intercept(i), movie);
  await page.waitForSelector('.prerollads-optout');
  await page.click('.prerollads-optout');
  r = await p;
  check('opt-out during loading', r.ms < 1500 && r.events.join() === 'OptOut', r);

  // 11. User-initiated flag
  await reset({ ShowAd: false, Reason: 'x', TimeoutSeconds: 8, Tags: [] });
  await page.evaluate(() => window.__deps.playbackManager.play({}));
  await page.evaluate(i => window.__intercept(i), movie);
  const u1 = await page.evaluate(() => window.__decisionUrl);
  await page.evaluate(i => window.__intercept(i), movie);
  const u2 = await page.evaluate(() => window.__decisionUrl);
  check('play() -> userInitiated=true, auto-next -> false', u1.includes('userInitiated=true') && u2.includes('userInitiated=false'), [u1, u2]);
  check('original play still called', (await page.evaluate(() => window.__played.length)) === 1);

  // 12. Preferences section
  await page.waitForSelector('[data-prerollads-section]');
  const order = await page.evaluate(() => [...document.querySelector('.readOnlyContent').children].map(c => c.className));
  check('preferences section before user section', order[0].includes('verticalSection') && order[1] === 'userSection', order);
  check('section text is French', (await page.textContent('[data-prerollads-section]')).includes('financer ce serveur'));
  await page.evaluate(() => { window.__posts = []; });
  await page.click('[data-prerollads-section] input');
  await page.waitForTimeout(100);
  check('toggle posts preference', JSON.stringify(await page.evaluate(() => window.__posts)) === JSON.stringify([['/PrerollAds/Preference', { AdsEnabled: true }]]));

  await page.screenshot({ path: 'prefs.png' });

  // 13. Hostile page: global CSS on video/button and a script pausing every <video> (themes, other plugins)
  await page.evaluate(() => {
    const st = document.createElement('style');
    st.id = 'hostile';
    st.textContent = 'video{position:fixed!important;left:186px!important;object-position:right!important;z-index:2147483647!important}button{display:none!important}';
    document.head.appendChild(st);
    window.__pauser = setInterval(() => document.querySelectorAll('video').forEach(v => v.pause()), 200);
  });
  await reset(decision([tag('local', BASE + '/static/vast.xml')]));
  p = page.evaluate(i => window.__intercept(i), movie);
  await page.waitForSelector('.prerollads-badge:not(.prerollads-hidden)');
  await page.waitForTimeout(1500);
  const iso = await page.evaluate(() => {
    const host = document.querySelector('prerollads-overlay');
    const v = host.shadowRoot.querySelector('video');
    const b = host.shadowRoot.querySelector('.prerollads-optout').getBoundingClientRect();
    return { found: document.querySelectorAll('video').length, left: v.getBoundingClientRect().left, time: v.currentTime, optOutVisible: b.width > 0 && b.height > 0 };
  });
  check('ad video hidden from page scripts (shadow DOM)', iso.found === 0, iso);
  check('page CSS cannot move the ad video', iso.left === 0, iso);
  check('page CSS cannot hide the buttons', iso.optOutVisible, iso);
  check('page script cannot pause the ad', iso.time > 1, iso);
  r = await p;
  check('hostile page: ad completes, media starts', r.events.join() === 'Impression,Complete', r);
  await page.evaluate(() => { clearInterval(window.__pauser); document.getElementById('hostile').remove(); });

  // 14. Paused ad shows a Resume button
  await reset(decision([tag('local', BASE + '/static/vast.xml')]));
  p = page.evaluate(i => window.__intercept(i), movie);
  await page.waitForSelector('.prerollads-badge:not(.prerollads-hidden)');
  await page.evaluate(() => document.querySelector('prerollads-overlay').shadowRoot.querySelector('video').pause());
  check('paused ad shows Resume', await page.waitForSelector('.prerollads-resume:not(.prerollads-hidden)', { timeout: 2000 }).then(() => true, () => false));
  await page.click('.prerollads-resume');
  check('Resume hides itself and plays', await page.waitForSelector('.prerollads-resume.prerollads-hidden', { state: 'attached', timeout: 2000 }).then(() => true, () => false));
  r = await p;
  check('resumed ad completes', r.events.join() === 'Impression,Complete', r);

  // 14b. Paused while the tab was hidden: resumes by itself when the tab is visible again; no PiP
  await reset(decision([tag('local', BASE + '/static/vast.xml')]));
  p = page.evaluate(i => window.__intercept(i), movie);
  await page.waitForSelector('.prerollads-badge:not(.prerollads-hidden)');
  const tabBack = await page.evaluate(async () => {
    const v = document.querySelector('prerollads-overlay').shadowRoot.querySelector('video');
    const pip = v.disablePictureInPicture;
    Object.defineProperty(document, 'hidden', { configurable: true, get: () => true });
    v.pause();
    document.dispatchEvent(new Event('visibilitychange'));
    await new Promise(r => setTimeout(r, 300));
    Object.defineProperty(document, 'hidden', { configurable: true, get: () => false });
    document.dispatchEvent(new Event('visibilitychange'));
    await new Promise(r => setTimeout(r, 500));
    delete document.hidden;
    return { pip, paused: v.paused };
  });
  check('ad cannot go picture-in-picture', tabBack.pip === true, tabBack);
  check('ad resumes when the tab is visible again', tabBack.paused === false, tabBack);
  r = await p;
  check('ad completes after tab switch', r.events.join() === 'Impression,Complete', r);

  // 15. Leaving the page during the ad cancels playback and removes the overlay
  await reset(decision([tag('local', BASE + '/static/vast.xml')]));
  p = page.evaluate(i => window.__intercept(i), movie);
  await page.waitForSelector('.prerollads-badge:not(.prerollads-hidden)');
  await page.evaluate(() => { location.hash = '#/home'; });
  r = await p;
  check('navigation during ad cancels playback', !!r.rejected && (await overlayCount()) === 0, r);

  // 16. Support banner: language follows Jellyfin (globalize), custom text as plain text, hidden when null
  const bannerText = async (d, locale) => {
    await reset(d, locale ? `window.__deps.globalize = { getCurrentLocale: () => '${locale}' }; window.__plugin.deps.globalize = window.__deps.globalize;` : '');
    if (locale) await page.evaluate(() => { window.__boot(); });
    const pr = page.evaluate(i => window.__intercept(i), movie);
    await page.waitForSelector('.prerollads-overlay');
    await page.waitForTimeout(300);
    const res = await page.evaluate(() => {
      const el = document.querySelector('prerollads-overlay').shadowRoot.querySelector('.prerollads-support');
      return { visible: !el.classList.contains('prerollads-hidden'), text: el.textContent, html: el.innerHTML, optOut: document.querySelector('prerollads-overlay').shadowRoot.querySelector('.prerollads-optout').textContent };
    });
    await page.click('.prerollads-optout');
    await pr;
    return res;
  };
  const withMsg = (m) => Object.assign(decision([tag('slow', BASE + '/slow.xml')]), { SupportMessage: m });
  let b = await bannerText(withMsg(''), null);
  check('banner: default text in French (page lang)', b.visible && b.text.startsWith('Cette publicité aide') && b.optOut === 'Ne plus afficher de publicités', b);
  b = await bannerText(withMsg(''), 'en-US');
  check('banner: follows Jellyfin language (English)', b.visible && b.text.startsWith('This ad helps') && b.optOut === "Don't show ads anymore", b);
  b = await bannerText(withMsg('<img src=x onerror="window.__xss=1">Merci !'), 'fr');
  check('banner: custom text shown literally (no HTML)', b.visible && b.text.startsWith('<img') && !b.html.includes('<img') && !(await page.evaluate(() => window.__xss)), b);
  b = await bannerText(withMsg(null), 'fr');
  check('banner: hidden when disabled', !b.visible, b);
  await page.evaluate(() => { delete window.__deps.globalize; delete window.__plugin.deps.globalize; });

  // 17. Google sample tags (network)
  if (!process.env.OFFLINE) {
    const G = 'https://pubads.g.doubleclick.net/gampad/ads?iu=/21775744923/external/single_ad_samples&sz=640x480&cust_params=sample_ct%3Dlinear&ciu_szs=300x250%2C728x90&gdfp_req=1&output=vast&unviewed_position_start=1&env=vp&impl=s&correlator=' + Date.now();
    await reset(decision([tag('gam-vast', G)], 10));
    p = page.evaluate(i => window.__intercept(i), movie);
    const started = await page.waitForSelector('.prerollads-badge:not(.prerollads-hidden)', { timeout: 10000 }).then(() => true, () => false);
    if (started) await page.screenshot({ path: 'vast-google.png' });
    await page.click('.prerollads-optout').catch(() => {});
    r = await p;
    check('google sample via VAST engine', started && r.events.join() === 'Impression,OptOut', r);

    await reset(decision([tag('gam-ima', G, 'Ima')], 10));
    p = page.evaluate(i => window.__intercept(i), movie);
    const imaStarted = await page.waitForFunction(() => window.__events.includes('Impression'), null, { timeout: 12000 }).then(() => true, () => false);
    if (imaStarted) { await page.waitForTimeout(1500); await page.screenshot({ path: 'ima-google.png' }); }
    await page.click('.prerollads-optout').catch(() => {});
    r = await p;
    check('google sample via IMA engine', r.events[0] === 'Impression' && (await overlayCount()) === 0, r);
  }

  await browser.close();
  console.log(failures ? failures + ' FAILURE(S)' : 'ALL PASSED');
  process.exit(failures ? 1 : 0);
})();
