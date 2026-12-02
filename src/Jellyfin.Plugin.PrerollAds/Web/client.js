/*!
 * Pre-roll Ads for Jellyfin - client script (GPL-3.0)
 * https://github.com/Impre-visible/jellyfin-plugin-preroll-ads
 *
 * Loaded by jellyfin-web's pluginManager as a "preplayintercept" plugin (see config.json "plugins").
 * ABSOLUTE RULE: an ad must never block playback. intercept() always resolves, whatever happens.
 */
(function () {
    'use strict';

    var LOG = '[PrerollAds]';
    // Replaced by the server with the plugin version (also used to bust the vast-client cache).
    var VERSION = '__PREROLLADS_VERSION__';
    var OVERLAY_Z = 2147483000;
    var DECISION_TIMEOUT_MS = 3000;
    var STALL_TIMEOUT_MS = 10000;
    var MAX_AD_PLAYTIME_MS = 3 * 60 * 1000;
    var USER_PLAY_WINDOW_MS = 2 * 60 * 1000;
    var IMA_SDK_URL = 'https://imasdk.googleapis.com/js/sdkloader/ima3.js';

    // Base URL of this script (".../PrerollAds/"), used to load the vendored vast-client from the same origin.
    var SCRIPT_BASE = (function () {
        try {
            return new URL('.', document.currentScript.src).href;
        } catch (e) {
            return null;
        }
    })();

    // ---------------------------------------------------------------- i18n

    var STRINGS = {
        en: {
            ad: 'Ad',
            optOut: "Don't show ads anymore",
            skip: 'Skip ad',
            skipIn: 'Skip in {0}',
            learnMore: 'Learn more',
            unmute: 'Unmute',
            resume: 'Resume',
            support: 'This ad helps keep this server free. Thank you for your support!',
            optedOutToast: 'Ads turned off. You can turn them back on in your settings.',
            sectionTitle: 'Ads',
            toggleLabel: 'Show ads before movies and episodes',
            toggleHelp: 'Ads help fund this server. You can turn them off at any time.',
            exempt: 'Your administrator turned ads off for your account.',
            saveError: 'Could not save your ad preference.'
        },
        fr: {
            ad: 'Publicité',
            optOut: 'Ne plus afficher de publicités',
            skip: 'Passer la pub',
            skipIn: 'Passer dans {0}',
            learnMore: 'En savoir plus',
            unmute: 'Activer le son',
            resume: 'Reprendre',
            support: 'Cette publicité aide à garder ce serveur gratuit. Merci pour votre soutien !',
            optedOutToast: 'Publicités désactivées. Vous pouvez les réactiver dans vos paramètres.',
            sectionTitle: 'Publicités',
            toggleLabel: 'Afficher des publicités avant les films et les épisodes',
            toggleHelp: 'Les publicités aident à financer ce serveur. Vous pouvez les désactiver à tout moment.',
            exempt: "Votre administrateur a désactivé les publicités pour votre compte.",
            saveError: "Impossible d'enregistrer votre préférence."
        }
    };

    // jellyfin-web's globalize, set by the plugin constructor: follows the user's Jellyfin display language.
    var globalizeRef = null;

    function lang() {
        var locale = null;
        try {
            locale = globalizeRef && globalizeRef.getCurrentLocale && globalizeRef.getCurrentLocale();
        } catch (e) { /* ignore */ }

        return String(locale || document.documentElement.lang || navigator.language || 'en').toLowerCase();
    }

    function t(key, arg) {
        var table = STRINGS[lang().split('-')[0]] || STRINGS.en;
        var s = table[key] || STRINGS.en[key] || key;
        return arg === undefined ? s : s.replace('{0}', arg);
    }

    function log() {
        try {
            console.debug.apply(console, [LOG].concat(Array.prototype.slice.call(arguments)));
        } catch (e) { /* ignore */ }
    }

    function warn() {
        try {
            console.warn.apply(console, [LOG].concat(Array.prototype.slice.call(arguments)));
        } catch (e) { /* ignore */ }
    }

    function formatTime(seconds) {
        seconds = Math.max(0, Math.ceil(seconds || 0));
        return Math.floor(seconds / 60) + ':' + String(seconds % 60).padStart(2, '0');
    }

    function withTimeout(promise, ms) {
        return new Promise(function (resolve, reject) {
            var timer = setTimeout(function () { reject(new Error('timeout')); }, Math.max(0, ms));
            Promise.resolve(promise).then(
                function (v) { clearTimeout(timer); resolve(v); },
                function (e) { clearTimeout(timer); reject(e); });
        });
    }

    // ---------------------------------------------------------------- server API

    function getApiClient(deps, serverId) {
        var sc = deps.ServerConnections;
        try {
            return (serverId && sc.getApiClient(serverId)) || sc.currentApiClient();
        } catch (e) {
            return null;
        }
    }

    function postJson(apiClient, path, body) {
        return apiClient.ajax({
            type: 'POST',
            url: apiClient.getUrl(path),
            data: JSON.stringify(body),
            contentType: 'application/json'
        });
    }

    function reportEvent(apiClient, type, tagId, reason) {
        // Fire and forget: stats must never delay or break playback.
        try {
            postJson(apiClient, 'PrerollAds/Events', { Type: type, TagId: tagId || null, Reason: reason || null }).catch(function () { /* ignore */ });
        } catch (e) { /* ignore */ }
    }

    // ---------------------------------------------------------------- user-initiated playback tracking

    // playbackManager.play() is only called when a user starts playback (not for auto-played next items),
    // so wrapping it tells "once per session" mode whether the next intercept is user initiated.
    var lastUserPlayAt = 0;

    function wrapPlay(playbackManager) {
        if (!playbackManager || typeof playbackManager.play !== 'function' || playbackManager.play.__prerollAds) {
            return;
        }

        var original = playbackManager.play;
        var wrapped = function () {
            lastUserPlayAt = Date.now();
            return original.apply(this, arguments);
        };
        wrapped.__prerollAds = true;
        playbackManager.play = wrapped;
    }

    function consumeUserPlayFlag() {
        var initiated = lastUserPlayAt > 0 && Date.now() - lastUserPlayAt < USER_PLAY_WINDOW_MS;
        lastUserPlayAt = 0;
        return initiated;
    }

    // ---------------------------------------------------------------- styles & overlay

    var CSS = [
        ':host{all:initial;}',
        '.prerollads-overlay{position:absolute;inset:0;background:#000;color:#fff;font:16px/1.3 "Noto Sans",system-ui,-apple-system,"Segoe UI",Roboto,sans-serif;overflow:hidden;}',
        '.prerollads-video,.prerollads-ima{position:absolute;inset:0;width:100%;height:100%;margin:0;padding:0;border:0;max-width:none;max-height:none;transform:none;}',
        '.prerollads-video{object-fit:contain;object-position:center;background:#000;}',
        '.prerollads-ima{z-index:1;}',
        '.prerollads-ui{position:absolute;inset:0;z-index:2;pointer-events:none;}',
        '.prerollads-ui button,.prerollads-ui a{pointer-events:auto;}',
        '.prerollads-badge{position:absolute;top:1em;left:1em;padding:.3em .6em;border-radius:.3em;background:rgba(0,0,0,.6);font-size:.9em;}',
        '.prerollads-learn{position:absolute;top:1em;right:1em;}',
        '.prerollads-support{position:absolute;top:1em;left:50%;transform:translateX(-50%);max-width:min(36em,calc(100% - 18em));padding:.45em .9em;border-radius:.3em;background:rgba(0,0,0,.65);font-size:.9em;text-align:center;}',
        '@media (max-width:640px){.prerollads-support{top:auto;bottom:4.2em;max-width:calc(100% - 2em);}}',
        '.prerollads-ima-mode .prerollads-support{top:auto;bottom:7.5em;}',
        '.prerollads-btn{font:inherit;color:#fff;background:rgba(0,0,0,.65);border:1px solid rgba(255,255,255,.5);border-radius:.3em;padding:.5em .9em;cursor:pointer;}',
        '.prerollads-btn:hover,.prerollads-btn:focus{background:rgba(255,255,255,.2);outline:2px solid #fff;outline-offset:1px;}',
        '.prerollads-optout{position:absolute;left:1em;bottom:1.2em;font-size:.85em;opacity:.85;}',
        '.prerollads-skip{position:absolute;right:1em;bottom:1.2em;}',
        '.prerollads-unmute{position:absolute;left:50%;bottom:1.2em;transform:translateX(-50%);}',
        '.prerollads-resume{position:absolute;left:50%;top:50%;transform:translate(-50%,-50%);font-size:1.3em;padding:.7em 1.4em;background:rgba(0,0,0,.75);}',
        '.prerollads-spinner{position:absolute;top:50%;left:50%;width:3em;height:3em;margin:-1.5em;border:.3em solid rgba(255,255,255,.25);border-top-color:#fff;border-radius:50%;animation:prerollads-spin 1s linear infinite;}',
        '@keyframes prerollads-spin{to{transform:rotate(360deg);}}',
        '.prerollads-hidden{display:none !important;}',
        '.prerollads-ima-mode .prerollads-badge,.prerollads-ima-mode .prerollads-skip,.prerollads-ima-mode .prerollads-learn{display:none !important;}',
        '.prerollads-ima-mode .prerollads-optout{bottom:4.5em;}'
    ].join('\n');

    function el(tag, className, text) {
        var node = document.createElement(tag);
        if (className) {
            node.className = className;
        }

        if (text) {
            node.textContent = text;
        }

        return node;
    }

    // The overlay lives in a shadow root: page CSS (themes, other plugins) cannot restyle it, and other
    // scripts' document.querySelector('video') cannot find, pause or resize the ad video.
    var HOST_STYLE = 'position:fixed !important;inset:0 !important;top:0 !important;left:0 !important;'
        + 'width:100vw !important;height:100vh !important;margin:0 !important;padding:0 !important;border:0 !important;'
        + 'transform:none !important;display:block !important;visibility:visible !important;opacity:1 !important;'
        + 'z-index:' + OVERLAY_Z + ' !important;';

    function createOverlay() {
        var host = document.createElement('prerollads-overlay');
        host.setAttribute('style', HOST_STYLE);
        var shadow = host.attachShadow ? host.attachShadow({ mode: 'open' }) : host;
        var style = document.createElement('style');
        style.textContent = CSS;
        shadow.appendChild(style);

        var root = el('div', 'prerollads-overlay');
        root.setAttribute('role', 'dialog');
        root.setAttribute('aria-label', t('ad'));

        var video = el('video', 'prerollads-video');
        video.setAttribute('playsinline', '');
        video.setAttribute('webkit-playsinline', '');
        video.preload = 'auto';
        // No picture-in-picture (Chromium can auto-open it on tab switch and leave the video paused on return)
        // and no casting of the ad.
        video.disablePictureInPicture = true;
        video.setAttribute('disablepictureinpicture', '');
        video.disableRemotePlayback = true;

        var ima = el('div', 'prerollads-ima prerollads-hidden');
        var ui = el('div', 'prerollads-ui');
        var spinner = el('div', 'prerollads-spinner');
        var badge = el('div', 'prerollads-badge prerollads-hidden');
        var learn = el('button', 'prerollads-btn prerollads-learn prerollads-hidden', t('learnMore'));
        var optOut = el('button', 'prerollads-btn prerollads-optout', t('optOut'));
        var skip = el('button', 'prerollads-btn prerollads-skip prerollads-hidden');
        var unmute = el('button', 'prerollads-btn prerollads-unmute prerollads-hidden', t('unmute'));
        var resume = el('button', 'prerollads-btn prerollads-resume prerollads-hidden', '\u25B6 ' + t('resume'));
        var support = el('div', 'prerollads-support prerollads-hidden');
        support.setAttribute('role', 'note');
        [learn, optOut, skip, unmute, resume].forEach(function (b) { b.type = 'button'; });

        ui.append(spinner, support, badge, learn, optOut, skip, unmute, resume);
        root.append(video, ima, ui);
        shadow.appendChild(root);

        // In fullscreen (e.g. auto-played next episode) only the fullscreen element is visible.
        (document.fullscreenElement || document.webkitFullscreenElement || document.body).appendChild(host);

        return {
            root: root,
            video: video,
            imaContainer: ima,
            spinner: spinner,
            badge: badge,
            learn: learn,
            optOut: optOut,
            skip: skip,
            unmute: unmute,
            resume: resume,
            support: support,
            show: function (node, visible) { node.classList.toggle('prerollads-hidden', !visible); },
            destroy: function () {
                try {
                    video.pause();
                    video.removeAttribute('src');
                    video.load();
                } catch (e) { /* ignore */ }

                host.remove();
            }
        };
    }

    // ---------------------------------------------------------------- VAST engine (vast-client, self-hosted)

    var vastLibPromise = null;

    function loadVastLib() {
        if (!vastLibPromise) {
            if (!SCRIPT_BASE) {
                return Promise.reject(new Error('script base unknown'));
            }

            vastLibPromise = import(SCRIPT_BASE + 'VastClient?v=' + encodeURIComponent(VERSION)).catch(function (e) {
                vastLibPromise = null;
                throw e;
            });
        }

        return vastLibPromise;
    }

    function pickLinearAd(response, video) {
        var target = Math.min(1080, (window.innerHeight || 720) * (window.devicePixelRatio || 1));
        var ads = (response && response.ads) || [];
        for (var i = 0; i < ads.length; i++) {
            var creatives = ads[i].creatives || [];
            for (var j = 0; j < creatives.length; j++) {
                var creative = creatives[j];
                if (creative.type !== 'linear') {
                    continue;
                }

                var files = (creative.mediaFiles || []).filter(function (f) {
                    // No VPAID/JS creatives, no adaptive streams: progressive files the browser can play.
                    return f.fileURL && !f.apiFramework && f.deliveryType !== 'streaming'
                        && /^video\//.test(f.mimeType || '') && video.canPlayType(f.mimeType) !== '';
                });
                if (!files.length) {
                    continue;
                }

                files.sort(function (a, b) {
                    return Math.abs((a.height || target) - target) - Math.abs((b.height || target) - target);
                });
                return { ad: ads[i], creative: creative, mediaFile: files[0] };
            }
        }

        return null;
    }

    function VastEngine(ctx, tag) {
        this.ctx = ctx;
        this.tag = tag;
        this.listeners = new AbortController();
        this.tracker = null;
        this.started = false;
        this.watchdog = null;
    }

    VastEngine.prototype.start = function () {
        var self = this;
        var ctx = self.ctx;
        var ui = ctx.ui;
        var video = ui.video;
        var on = function (target, type, fn) { target.addEventListener(type, fn, { signal: self.listeners.signal }); };

        return loadVastLib().catch(function (e) {
            self.reason = 'ScriptLoad';
            throw e;
        }).then(function (lib) {
            var client = new lib.VASTClient();
            var remaining = Math.max(1000, ctx.deadline - Date.now());
            return client.get(self.tag.Url, { timeout: remaining, wrapperLimit: 5, resolveAll: true }).catch(function (e) {
                // Network error, blocked request (ad blocker, DNS filter), CORS, timeout or invalid XML.
                self.reason = 'VastFetch';
                throw e;
            }).then(function (response) {
                var pick = pickLinearAd(response, video);
                if (!pick) {
                    try {
                        // VAST error 303: no ad / no playable media.
                        client.getParser().trackVastError(response.errorURLTemplates || [], { ERRORCODE: 303 });
                    } catch (e) { /* ignore */ }

                    return 'nofill';
                }

                var tracker = new lib.VASTTracker(client, pick.ad, pick.creative);
                self.tracker = tracker;
                var skipDelay = typeof pick.creative.skipDelay === 'number' ? pick.creative.skipDelay : null;
                var clickThrough = pick.creative.videoClickThroughURLTemplate;

                return new Promise(function (resolve) {
                    var lastProgressAt = Date.now();

                    tracker.on('clickthrough', function (url) {
                        try {
                            video.pause();
                            window.open(url, '_blank', 'noopener');
                        } catch (e) { /* ignore */ }
                    });

                    on(video, 'loadedmetadata', function () { tracker.setDuration(video.duration); });
                    on(video, 'playing', function () {
                        tracker.setPaused(false);
                        if (!self.started) {
                            self.started = true;
                            tracker.trackImpression();
                            ctx.onStarted();
                            ui.badge.textContent = t('ad') + ' · ' + formatTime(video.duration - video.currentTime);
                            ui.show(ui.badge, true);
                            ui.show(ui.learn, !!clickThrough);
                        }
                    });
                    on(video, 'pause', function () {
                        if (!video.ended) {
                            tracker.setPaused(true);
                            // Paused (by the browser, the OS media keys or another script): let the user resume.
                            ui.show(ui.resume, self.started);
                        }
                    });
                    on(video, 'play', function () { ui.show(ui.resume, false); });
                    on(ui.resume, 'click', function () {
                        video.play().catch(function () {
                            video.muted = true;
                            video.play().catch(function () { /* the watchdog / hard cap will end it */ });
                        });
                    });
                    on(video, 'timeupdate', function () {
                        lastProgressAt = Date.now();
                        tracker.setProgress(video.currentTime);
                        var left = (video.duration || 0) - video.currentTime;
                        ui.badge.textContent = t('ad') + ' · ' + formatTime(left);
                        if (skipDelay !== null) {
                            ui.show(ui.skip, true);
                            var wait = skipDelay - video.currentTime;
                            ui.skip.disabled = wait > 0;
                            ui.skip.textContent = wait > 0 ? t('skipIn', Math.ceil(wait)) : t('skip') + ' ›';
                        }
                    });
                    on(video, 'volumechange', function () { tracker.setMuted(video.muted); });
                    on(video, 'ended', function () {
                        tracker.complete();
                        resolve('complete');
                    });
                    on(video, 'error', function () {
                        tracker.error({ ERRORCODE: self.started ? 405 : 401 });
                        self.reason = 'Media';
                        warn('ad media error', video.error && video.error.code, pick.mediaFile.fileURL);
                        resolve('error');
                    });
                    on(video, 'click', function () {
                        if (self.started && clickThrough) {
                            tracker.click();
                        }
                    });
                    on(ui.learn, 'click', function () { tracker.click(); });
                    on(ui.skip, 'click', function () {
                        if (!ui.skip.disabled) {
                            tracker.skip();
                            resolve('skip');
                        }
                    });
                    on(ui.unmute, 'click', function () {
                        video.muted = false;
                        ui.show(ui.unmute, false);
                    });

                    // A stalled ad must not hold the media hostage.
                    self.watchdog = setInterval(function () {
                        if (self.started && !video.paused && Date.now() - lastProgressAt > STALL_TIMEOUT_MS) {
                            self.reason = 'Stall';
                            resolve('error');
                        }

                        // Whatever paused the ad (tab switch, OS media keys, browser, another script), and even if
                        // no pause event fired: while it is paused, offer to resume.
                        if (self.started && !video.ended) {
                            ui.show(ui.resume, video.paused);
                        }
                    }, 500);

                    // Back on the tab with the ad paused: resume by itself.
                    on(document, 'visibilitychange', function () {
                        if (!document.hidden && self.started && video.paused && !video.ended) {
                            video.play().catch(function () { ui.show(ui.resume, true); });
                        }
                    });

                    video.src = pick.mediaFile.fileURL;
                    video.play().catch(function (err) {
                        if (err && err.name === 'NotAllowedError') {
                            // Autoplay with sound blocked: play muted and offer to unmute.
                            video.muted = true;
                            ui.show(ui.unmute, true);
                            video.play().catch(function () {
                                self.reason = 'Autoplay';
                                resolve('error');
                            });
                        } else {
                            self.reason = 'Media';
                            warn('ad play() failed', err && err.name, err && err.message);
                            resolve('error');
                        }
                    });
                });
            });
        });
    };

    VastEngine.prototype.destroy = function (reason) {
        try {
            if (this.tracker && this.started && (reason === 'optout' || reason === 'abort')) {
                this.tracker.close();
            }
        } catch (e) { /* ignore */ }

        clearInterval(this.watchdog);
        this.listeners.abort();
        try {
            this.ctx.ui.video.pause();
            this.ctx.ui.video.removeAttribute('src');
            this.ctx.ui.video.muted = false;
        } catch (e) { /* ignore */ }

        ['badge', 'learn', 'skip', 'unmute', 'resume'].forEach(function (k) { this.ctx.ui.show(this.ctx.ui[k], false); }, this);
    };

    // ---------------------------------------------------------------- Google IMA engine (optional)

    var imaPromise = null;

    function loadIma(timeoutMs) {
        if (window.google && window.google.ima) {
            return Promise.resolve(window.google.ima);
        }

        if (!imaPromise) {
            imaPromise = new Promise(function (resolve, reject) {
                var script = document.createElement('script');
                script.src = IMA_SDK_URL;
                script.async = true;
                script.onload = function () {
                    if (window.google && window.google.ima) {
                        resolve(window.google.ima);
                    } else {
                        reject(new Error('IMA SDK loaded without google.ima'));
                    }
                };
                script.onerror = function () { reject(new Error('IMA SDK blocked or unreachable')); };
                document.head.appendChild(script);
            }).catch(function (e) {
                imaPromise = null;
                throw e;
            });
        }

        return withTimeout(imaPromise, timeoutMs);
    }

    function ImaEngine(ctx, tag) {
        this.ctx = ctx;
        this.tag = tag;
        this.started = false;
        this.adsManager = null;
        this.adsLoader = null;
        this.displayContainer = null;
        this.onResize = null;
    }

    ImaEngine.prototype.start = function () {
        var self = this;
        var ctx = self.ctx;
        var ui = ctx.ui;

        return loadIma(Math.max(500, ctx.deadline - Date.now())).catch(function (e) {
            self.reason = 'SdkLoad';
            throw e;
        }).then(function (ima) {
            ui.root.classList.add('prerollads-ima-mode');
            ui.show(ui.imaContainer, true);
            try {
                ima.settings.setLocale(lang().split('-')[0]);
            } catch (e) { /* ignore */ }

            var w = function () { return ui.root.clientWidth || window.innerWidth; };
            var h = function () { return ui.root.clientHeight || window.innerHeight; };

            self.displayContainer = new ima.AdDisplayContainer(ui.imaContainer, ui.video);
            self.displayContainer.initialize();
            self.adsLoader = new ima.AdsLoader(self.displayContainer);

            return new Promise(function (resolve) {
                var completed = false;

                var onError = function (ev) {
                    var code = 0;
                    try {
                        code = ev.getError().getErrorCode();
                    } catch (e) { /* ignore */ }

                    warn('IMA error', code);
                    // 1009: empty VAST response; 303: no ads after wrappers.
                    if (!self.started && (code === 1009 || code === 303)) {
                        resolve('nofill');
                        return;
                    }

                    self.reason = [400, 401, 402, 403, 405, 1007].indexOf(code) >= 0 ? 'Media'
                        : [100, 101, 102, 301, 302, 1010, 1012].indexOf(code) >= 0 ? 'VastFetch' : 'Other';
                    resolve('error');
                };

                self.adsLoader.addEventListener(ima.AdErrorEvent.Type.AD_ERROR, onError, false);
                self.adsLoader.addEventListener(ima.AdsManagerLoadedEvent.Type.ADS_MANAGER_LOADED, function (loaded) {
                    var settings = new ima.AdsRenderingSettings();
                    settings.restoreCustomPlaybackStateOnAdBreakComplete = false;
                    settings.loadVideoTimeout = Math.max(1000, ctx.deadline - Date.now());
                    var mgr = loaded.getAdsManager({ currentTime: 0, duration: 0 }, settings);
                    self.adsManager = mgr;

                    mgr.addEventListener(ima.AdErrorEvent.Type.AD_ERROR, onError, false);
                    mgr.addEventListener(ima.AdEvent.Type.STARTED, function (ev) {
                        var ad = ev.getAd();
                        if (ad && !ad.isLinear()) {
                            return;
                        }

                        if (!self.started) {
                            self.started = true;
                            ctx.onStarted();
                        }
                    }, false);
                    mgr.addEventListener(ima.AdEvent.Type.COMPLETE, function () { completed = true; }, false);
                    mgr.addEventListener(ima.AdEvent.Type.SKIPPED, function () { resolve('skip'); }, false);
                    var done = function () { resolve(self.started ? 'complete' : (completed ? 'complete' : 'nofill')); };
                    mgr.addEventListener(ima.AdEvent.Type.ALL_ADS_COMPLETED, done, false);
                    mgr.addEventListener(ima.AdEvent.Type.CONTENT_RESUME_REQUESTED, done, false);

                    self.onResize = function () {
                        try {
                            mgr.resize(w(), h(), ima.ViewMode.FULLSCREEN);
                        } catch (e) { /* ignore */ }
                    };
                    window.addEventListener('resize', self.onResize);

                    try {
                        mgr.init(w(), h(), ima.ViewMode.FULLSCREEN);
                        mgr.start();
                    } catch (e) {
                        self.reason = 'Other';
                        resolve('error');
                    }
                }, false);

                var request = new ima.AdsRequest();
                request.adTagUrl = self.tag.Url;
                request.linearAdSlotWidth = w();
                request.linearAdSlotHeight = h();
                request.nonLinearAdSlotWidth = w();
                request.nonLinearAdSlotHeight = Math.floor(h() / 3);
                request.vastLoadTimeout = Math.max(1000, ctx.deadline - Date.now());
                request.setAdWillAutoPlay(true);
                request.setAdWillPlayMuted(false);
                self.adsLoader.requestAds(request);
            });
        });
    };

    ImaEngine.prototype.destroy = function () {
        if (this.onResize) {
            window.removeEventListener('resize', this.onResize);
        }

        [this.adsManager, this.adsLoader, this.displayContainer].forEach(function (o) {
            try {
                if (o) {
                    o.destroy();
                }
            } catch (e) { /* ignore */ }
        });

        var ui = this.ctx.ui;
        ui.imaContainer.innerHTML = '';
        ui.show(ui.imaContainer, false);
        ui.root.classList.remove('prerollads-ima-mode');
    };

    // ---------------------------------------------------------------- ad session (waterfall)

    function runAdSession(deps, apiClient, decision, startedAt) {
        var ui = createOverlay();
        if (typeof decision.SupportMessage === 'string') {
            // Admin text as-is (textContent: never interpreted as HTML), or the default in the user's language.
            ui.support.textContent = decision.SupportMessage || t('support');
            ui.show(ui.support, true);
        }

        var deadline = startedAt + Math.max(1, decision.TimeoutSeconds || 8) * 1000;
        var finished = false;
        var abortCurrent = null;
        var engine = null;
        var adStarted = false;
        var hardCapTimer = null;
        var startTimer = null;

        try {
            deps.loading.hide();
        } catch (e) { /* ignore */ }

        // Abort the running attempt with a reason; resolves the race in runTag().
        function abort(reason) {
            if (abortCurrent) {
                abortCurrent(reason);
            }
        }

        var optOutPromise = new Promise(function (resolve) {
            ui.optOut.addEventListener('click', function () {
                if (finished) {
                    return;
                }

                postJson(apiClient, 'PrerollAds/Preference', { AdsEnabled: false }).catch(function (e) { log('opt-out save failed', e); });
                reportEvent(apiClient, 'OptOut', null);
                try {
                    deps.toast(t('optedOutToast'));
                } catch (e) { /* ignore */ }

                resolve('optout');
                abort('optout');
            });
        });

        // Leaving the page during the ad: stop it and cancel the playback the user walked away from,
        // instead of leaving a paused overlay behind.
        var onNavigate = null;
        var navigatePromise = new Promise(function (resolve) {
            onNavigate = function () {
                if (!finished) {
                    resolve('navigate');
                    abort('navigate');
                }
            };
            window.addEventListener('hashchange', onNavigate);
            window.addEventListener('popstate', onNavigate);
        });

        function runTag(tag) {
            var ctx = {
                ui: ui,
                deadline: deadline,
                onStarted: function () {
                    adStarted = true;
                    clearTimeout(startTimer);
                    ui.show(ui.spinner, false);
                    reportEvent(apiClient, 'Impression', tag.Id);
                    hardCapTimer = setTimeout(function () {
                        if (engine) {
                            engine.reason = 'Stall';
                        }

                        abort('error');
                    }, MAX_AD_PLAYTIME_MS);
                }
            };
            engine = tag.Engine === 'Ima' ? new ImaEngine(ctx, tag) : new VastEngine(ctx, tag);

            var aborted = new Promise(function (resolve) { abortCurrent = resolve; });
            var run;
            try {
                run = engine.start();
            } catch (e) {
                engine.reason = 'Other';
            run = Promise.resolve('error');
            }

            var current = engine;
            return Promise.race([run.catch(function (e) { warn('tag failed', tag.Name, e); return 'error'; }), aborted])
                .then(function (outcome) {
                    try {
                        current.destroy(outcome);
                    } catch (e) { /* ignore */ }

                    var reason = outcome === 'nofill' ? 'NoFill' : (outcome === 'error' ? (current.reason || 'Other') : null);
                    engine = null;
                    abortCurrent = null;
                    clearTimeout(hardCapTimer);
                    return { outcome: outcome, reason: reason };
                });
        }

        // No ad started before the deadline: give up and play the media.
        startTimer = setTimeout(function () {
            if (!adStarted) {
                abort('timeout');
            }
        }, Math.max(0, deadline - Date.now()));

        var tags = decision.Tags || [];
        var chain = tags.reduce(function (previous, tag) {
            return previous.then(function (state) {
                if (state.done) {
                    return state;
                }

                if (Date.now() >= deadline) {
                    return { done: true, outcome: 'timeout', tag: tag };
                }

                return runTag(tag).then(function (result) {
                    var outcome = result.outcome;
                    if (result.reason) {
                        warn('tag', tag.Name, '->', outcome, '(' + result.reason + ')');
                    } else {
                        log('tag', tag.Name, '->', outcome);
                    }

                    if (outcome === 'error' || outcome === 'nofill') {
                        reportEvent(apiClient, 'Error', tag.Id, result.reason);
                        // Once an ad was shown, do not chain another one.
                        return { done: adStarted, outcome: outcome, tag: tag };
                    }

                    return { done: true, outcome: outcome, tag: tag };
                });
            });
        }, Promise.resolve({ done: false }));

        return Promise.race([
            chain,
            optOutPromise.then(function () { return { done: true, outcome: 'optout' }; }),
            navigatePromise.then(function () { return { done: true, outcome: 'navigate' }; })
        ])
            .then(function (state) {
                if (state.outcome === 'complete') {
                    reportEvent(apiClient, 'Complete', state.tag && state.tag.Id);
                } else if (state.outcome === 'skip') {
                    reportEvent(apiClient, 'Skip', state.tag && state.tag.Id);
                } else if (state.outcome === 'timeout') {
                    reportEvent(apiClient, 'Timeout', state.tag && state.tag.Id);
                }

                return state.outcome;
            })
            .finally(function () {
                finished = true;
                window.removeEventListener('hashchange', onNavigate);
                window.removeEventListener('popstate', onNavigate);
                abort('abort');
                clearTimeout(startTimer);
                clearTimeout(hardCapTimer);
                ui.destroy();
            });
    }

    function runPreroll(deps, options) {
        // Consume the flag first so it never leaks to the next (auto-played) item.
        var userInitiated = consumeUserPlayFlag();
        var item = options && options.item;
        if (!item || item.MediaType !== 'Video' || (item.Type !== 'Movie' && item.Type !== 'Episode')) {
            return Promise.resolve();
        }

        var apiClient = getApiClient(deps, item.ServerId);
        if (!apiClient || !apiClient.getCurrentUserId || !apiClient.getCurrentUserId()) {
            return Promise.resolve();
        }

        var startedAt = Date.now();
        var url = apiClient.getUrl('PrerollAds/Decision', { itemId: item.Id, userInitiated: userInitiated });
        return withTimeout(apiClient.getJSON(url), DECISION_TIMEOUT_MS).then(function (decision) {
            log('decision', decision && decision.Reason);
            if (!decision || !decision.ShowAd || !decision.Tags || !decision.Tags.length) {
                return undefined;
            }

            return runAdSession(deps, apiClient, decision, startedAt).then(function (outcome) {
                if (outcome === 'navigate') {
                    // The user left the page during the ad: cancel this playback.
                    return 'cancel';
                }

                if (options.fullscreen) {
                    try {
                        deps.loading.show();
                    } catch (e) { /* ignore */ }
                }
            });
        });
    }

    // ---------------------------------------------------------------- user preferences section

    function currentPageUserId() {
        var query = (window.location.hash.split('?')[1] || window.location.search.slice(1));
        return new URLSearchParams(query).get('userId');
    }

    function buildPreferenceSection(apiClient, deps, pref) {
        var section = el('div', 'verticalSection verticalSection-extrabottompadding');
        section.setAttribute('data-prerollads-section', '');

        var title = el('h2', 'sectionTitle headerUsername', t('sectionTitle'));
        title.style.paddingLeft = '0.25em';

        var container = el('div', 'checkboxContainer checkboxContainer-withDescription');
        container.style.paddingLeft = '0.25em';
        // Parsed from markup so jellyfin-web's custom-elements polyfill upgrades it to emby-checkbox.
        var label = document.createElement('label');
        label.className = 'emby-checkbox-label';
        label.innerHTML = '<input type="checkbox" is="emby-checkbox" />';
        var input = label.querySelector('input');
        input.checked = !!pref.AdsEnabled && !pref.IsExempt;
        input.disabled = !!pref.IsExempt;
        label.append(el('span', null, t('toggleLabel')));
        var help = el('div', 'fieldDescription checkboxFieldDescription', pref.IsExempt ? t('exempt') : t('toggleHelp'));
        container.append(label, help);
        section.append(title, container);

        input.addEventListener('change', function () {
            var wanted = input.checked;
            input.disabled = true;
            postJson(apiClient, 'PrerollAds/Preference', { AdsEnabled: wanted })
                .catch(function () {
                    input.checked = !wanted;
                    try {
                        deps.toast(t('saveError'));
                    } catch (e) { /* ignore */ }
                })
                .finally(function () { input.disabled = false; });
        });

        return section;
    }

    function watchPreferencesPage(deps) {
        var pending = false;

        function check() {
            pending = false;
            var content = document.querySelector('#myPreferencesMenuPage .readOnlyContent');
            if (!content || content.hasAttribute('data-prerollads-processed')) {
                return;
            }

            content.setAttribute('data-prerollads-processed', '');
            var apiClient = getApiClient(deps, null);
            var me = apiClient && apiClient.getCurrentUserId && apiClient.getCurrentUserId();
            var pageUser = currentPageUserId();
            // Only on the signed-in user's own settings (an admin viewing someone else's page gets nothing).
            if (!me || (pageUser && pageUser.replace(/-/g, '').toLowerCase() !== me.replace(/-/g, '').toLowerCase())) {
                return;
            }

            apiClient.getJSON(apiClient.getUrl('PrerollAds/Preference')).then(function (pref) {
                if (!pref || !pref.PluginEnabled || !content.isConnected) {
                    return;
                }

                var section = buildPreferenceSection(apiClient, deps, pref);
                var before = content.querySelector('.adminSection') || content.querySelector('.userSection');
                content.insertBefore(section, before);
            }).catch(function (e) { log('preference load failed', e); });
        }

        new MutationObserver(function () {
            if (!pending) {
                pending = true;
                requestAnimationFrame(check);
            }
        }).observe(document.body, { childList: true, subtree: true });
        check();
    }

    // ---------------------------------------------------------------- jellyfin-web plugin

    class PrerollAdsPlugin {
        constructor(deps) {
            this.name = 'Pre-roll Ads';
            this.id = 'prerollads';
            this.type = 'preplayintercept';
            this.priority = 0;
            // Run after built-in interceptors (e.g. play access validation) so we never show an ad for a denied playback.
            this.order = 100;
            this.deps = deps || {};
            globalizeRef = this.deps.globalize || null;
            try {
                console.info(LOG, 'client', VERSION, 'loaded');
            } catch (e) { /* ignore */ }

            try {
                wrapPlay(this.deps.playbackManager);
            } catch (e) {
                log('could not wrap playbackManager.play', e);
            }

            var deps2 = this.deps;
            var startWatcher = function () {
                try {
                    watchPreferencesPage(deps2);
                } catch (e) {
                    log('preferences watcher failed', e);
                }
            };
            if (document.body) {
                startWatcher();
            } else {
                document.addEventListener('DOMContentLoaded', startWatcher);
            }
        }

        intercept(options) {
            var self = this;
            // A rejection cancels playback in jellyfin-web: only done when the user left the page during the ad.
            // Any failure of ours resolves, so the media plays.
            return new Promise(function (resolve, reject) {
                try {
                    runPreroll(self.deps, options).then(function (result) {
                        if (result === 'cancel') {
                            try {
                                self.deps.loading.hide();
                            } catch (e) { /* ignore */ }

                            reject(new Error('Playback cancelled: user left during the pre-roll'));
                        } else {
                            resolve();
                        }
                    }, function (e) {
                        log('pre-roll skipped:', e && e.message ? e.message : e);
                        resolve();
                    });
                } catch (e) {
                    log('pre-roll crashed:', e);
                    resolve();
                }
            });
        }
    }

    window.PrerollAdsPlugin = function () {
        return Promise.resolve(PrerollAdsPlugin);
    };
})();
