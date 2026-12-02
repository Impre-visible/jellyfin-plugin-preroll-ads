/* Pre-roll Ads client - placeholder, replaced in the next commit. */
(function () {
    'use strict';
    window.PrerollAdsPlugin = async function () {
        return class PrerollAdsPlugin {
            constructor() {
                this.name = 'Pre-roll Ads';
                this.id = 'prerollads';
                this.type = 'preplayintercept';
                this.priority = 0;
            }

            intercept() {
                return Promise.resolve();
            }
        };
    };
})();
