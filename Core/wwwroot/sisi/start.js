(function () {
	'use strict';

    window.lampa_settings = {
        account_use: false,
        account_sync: false,
        socket_use: false,
        plugins_use: false,
        lang_use: false
    }

    if(!localStorage.getItem('background')){
        localStorage.setItem('background', 'false')
    }
	
	if(!localStorage.getItem('animation')){
        localStorage.setItem('animation', 'false')
    }

    if(!localStorage.getItem('activity')){
        localStorage.setItem('activity',JSON.stringify({
            component: 'start'
        }))
    }

    // === hls.js (SISI): cat tien to PNG + nang timeout cho CDN cham ===
    // loader.js tu `new Hls` khong truyen config nen mac dinh 10s/20s, dung
    // o ban 1.1.2 cu. Patch DefaultConfig + loader cho moi instance.
    // hls.js duoc loader.js nap dong (./vender/hls/hls.js) nen phai hook
    // ca gia tri san co lan gia tri gan sau (setter bat plain assignment).
    (function patchSisiHls() {
        var PACKET = 188, PACKETS = 5, SCAN_LIMIT = 16 * 1024;
        function findTsOffset(bytes) {
            if (!bytes || bytes.length < PACKET * PACKETS) return -1;
            var limit = Math.min(bytes.length - PACKET * PACKETS, SCAN_LIMIT);
            for (var offset = 0; offset <= limit; offset++) {
                var aligned = true;
                for (var p = 0; p < PACKETS; p++) {
                    if (bytes[offset + p * PACKET] !== 0x47) { aligned = false; break; }
                }
                if (aligned) return offset;
            }
            return -1;
        }
        function strip(response) {
            try {
                var data = response && response.data;
                if (!data || typeof data === 'string') return;
                var bytes = data instanceof Uint8Array ? data : new Uint8Array(data);
                // hls.js 1.7 tra response.data la ArrayBuffer
                if (!bytes.length) return;
                var offset = findTsOffset(bytes);
                if (offset <= 0) return;
                response.data = bytes.buffer.slice(bytes.byteOffset + offset, bytes.byteOffset + bytes.byteLength);
            } catch (e) {}
        }
        function tune(H) {
            var c = H.DefaultConfig;
            c.manifestLoadingTimeOut = 60000;
            c.manifestLoadingMaxRetryTimeout = 60000;
            c.levelLoadingTimeOut = 60000;
            c.levelLoadingMaxRetryTimeout = 60000;
            c.fragLoadingTimeOut = 120000;
            c.fragLoadingMaxRetry = 8;
            c.fragLoadingRetryDelay = 1000;
            c.fragLoadingMaxRetryTimeout = 120000;
            // ABR nhe cho mang yeu/box yeu: theo kich thuoc player, bo test
            // bang thong o segment dau.
            c.capLevelToPlayerSize = true;
            c.testBandwidth = false;
        }
        function patch(H) {
            if (!H || !H.DefaultConfig || H.__lampacSisiPatch) return;
            H.__lampacSisiPatch = true;
            tune(H);
            try {
                var Base = H.DefaultConfig.loader;
                if (Base) {
                    var StripLoader = class extends Base {
                        load(context, config, callbacks) {
                            var onSuccess = callbacks.onSuccess;
                            callbacks.onSuccess = function (response, stats, loadedContext, details) {
                                strip(response);
                                onSuccess(response, stats, loadedContext, details);
                            };
                            return super.load(context, config, callbacks);
                        }
                    };
                    H.DefaultConfig.loader = StripLoader;
                    if (H.DefaultConfig.fLoader) H.DefaultConfig.fLoader = StripLoader;
                }
            } catch (e) {}
        }
        var current = window.Hls;
        try {
            Object.defineProperty(window, 'Hls', {
                configurable: true,
                get: function () { return current; },
                set: function (v) { current = v; patch(v); }
            });
        } catch (e) { current = window.Hls; }
        patch(current);
    })();
})();