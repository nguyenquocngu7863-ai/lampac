(function () {
    var taskId = null;
    var heartbeatTimer = null;
    var hlsTimeoutTimer = null;

    function getHlsConstructor() {
        if (typeof window !== 'undefined' && window.Hls)
            return window.Hls;

        // `Hls` is not necessarily loaded when this plugin is evaluated.
        // `typeof` keeps this safe on old WebViews where the global is absent.
        if (typeof Hls !== 'undefined')
            return Hls;

        return null;
    }

    function applyHlsTimeouts() {
        var hls = getHlsConstructor();
        if (!hls || !hls.DefaultConfig)
            return false;

        // hls.js 1.x keeps fragment timeout separately from the manifest
        // timeout. GStreamer may need long to produce a cold segment; use
        // generous timeouts so playback waits instead of erroring early.
        var config = hls.DefaultConfig;
        config.manifestLoadingTimeOut = 120000;
        config.manifestLoadingMaxRetryTimeout = 120000;
        config.levelLoadingTimeOut = 120000;
        config.levelLoadingMaxRetryTimeout = 120000;
        config.fragLoadingTimeOut = 120000;
        config.fragLoadingMaxRetry = 6;
        config.fragLoadingRetryDelay = 1000;
        config.fragLoadingMaxRetryTimeout = 120000;

        return true;
    }

    function tuneHlsTimeouts() {
        try {
            if (applyHlsTimeouts()) {
                if (hlsTimeoutTimer) {
                    clearInterval(hlsTimeoutTimer);
                    hlsTimeoutTimer = null;
                }
                return;
            }

            // Some Lampa builds load hls.js lazily immediately before the
            // player is created. Retry briefly instead of silently leaving the
            // library's 10/20-second defaults in place.
            if (hlsTimeoutTimer)
                return;

            var attempts = 0;
            hlsTimeoutTimer = setInterval(function () {
                attempts++;

                if (applyHlsTimeouts() || attempts >= 120) {
                    clearInterval(hlsTimeoutTimer);
                    hlsTimeoutTimer = null;
                }
            }, 250);
        } catch (error) {
            console.log('GStreamer', 'could not tune hls.js timeouts', error);
        }
    }

    function account(url) {
        url = url + '';
        if (url.indexOf('account_email=') == -1) {
            var email = Lampa.Storage.get('account_email');
            if (email) url = Lampa.Utils.addUrlComponent(url, 'account_email=' + encodeURIComponent(email));
        }
        if (url.indexOf('uid=') == -1) {
            var uid = Lampa.Storage.get('lampac_unic_id', '');
            if (uid) url = Lampa.Utils.addUrlComponent(url, 'uid=' + encodeURIComponent(uid));
        }
        if (url.indexOf('token=') == -1) {
            var token = '{token}';
            if (token != '') url = Lampa.Utils.addUrlComponent(url, 'token={token}');
        }
        return url;
    }

    function resolveMediaUrl(data) {
        if (data && data.url) return data.url;
        return '';
    }

    function isMkvSource(data) {
        var url = resolveMediaUrl(data);
        if (!url) return false;

        if (
            /\/dlna\/stream(?:\?|$)/i.test(url) &&
            /[?&]path=[^&#]*\.(?:mkv|avi)(?:[&#]|$)/i.test(url)
        ) {
            return true;
        }

        url = url.split('#')[0].split('?')[0];

        return (
            /\.mkv$/i.test(url) ||
            /\.avi$/i.test(url) ||
            /\/lite\/pidtor\//i.test(url)
        );
    }

    // Link m3u8 cua trio Nga (mirage/spectre/phantom) ban 2160p/4K thuong la
    // AV1 — TV cu khong decode noi. Dua qua GST transcode nhu MKV.
    function isTrioUhdSource(data) {
        var url = resolveMediaUrl(data);
        if (!url) return false;
        if (url.indexOf('/lite/mirage/') == -1 && url.indexOf('/lite/spectre/') == -1 && url.indexOf('/lite/phantom/') == -1 && url.indexOf('/lite/rustrio/') == -1)
            return false;
        if (url.indexOf('.m3u8') == -1) return false;
        var label = ((data && data.voice_name) || '') + ' ' + ((data && data.title) || '');
        return /2160|4k|uhd|av1/i.test(label);
    }

    function nameAudioCodec(capsName) {
        var codec = (capsName || '')
            .replace(/^audio\/x-/i, '')
            .replace(/^audio\//i, '')
            .toLowerCase();

        var names = {
            ac3: 'AC-3',
            eac3: 'E-AC-3',
            aac: 'AAC',
            mp3: 'MP3',
            opus: 'Opus',
            vorbis: 'Vorbis',
            flac: 'FLAC',
            dts: 'DTS',
            truehd: 'TrueHD'
        };

        return names[codec] || codec.toUpperCase();
    }

    function formatAudioItem(track, index) {
        var title = track.title || ('Аудиодорожка #' + (index + 1));
        var lang = (track.language || '').toUpperCase();
        var codec = nameAudioCodec(track.capsName);

        var rate = track.rate
            ? Math.round(track.rate / 1000) + ' kHz'
            : '';

        var subtitleParts = [];

        if (lang && lang !== 'UND') subtitleParts.push(lang);
        if (codec) subtitleParts.push(codec);
        if (rate) subtitleParts.push(rate);

        return {
            title: title,
            subtitle: subtitleParts.join(' • '),
            padName: track.padName,
            audioIndex: index || 0
        };
    }

    function createPlaylist(data, audioIndex) {
        var playlist = []

        if (data.playlist && Array.isArray(data.playlist)) {
            data.playlist.forEach(function (p) {
                if (!p || typeof p.url !== 'string' || !p.url)
                    return;
                // Copy giu season/episode/id: Lampa dinh vi trong playlist
                // theo url roi episode/season, thieu la rot ve tap dau
                // (port tu upstream). preload/stat/m3u -> play keo probe
                // khoi 502. Tang timeout manifest cho ep lanh.
                var item = Object.assign({}, p);
                item.url_orig = p.url;
                var src = (p.url + '').replace(/&(preload|stat|m3u)/g, '&play');
                item.url = account('{localhost}/gst/start.m3u8?linkencode=' + encodeURIComponent(Lampa.Base64.encode(src))) + '&audio=' + (audioIndex || 0);
                item.hls_type = 'hlsjs';
                item.hls_manifest_timeout = 90000;
                playlist.push(item)
            })
        }

        return playlist
    }

    function objectField(object, name) {
        if (!object)
            return undefined;

        if (object[name] !== undefined)
            return object[name];

        var pascalName = name.charAt(0).toUpperCase() + name.slice(1);
        return object[pascalName];
    }

    function isLargeHdrSource(json) {
        var probe = objectField(json, 'probe');
        var video = objectField(probe, 'video');
        if (!video)
            return false;

        var width = Number(objectField(video, 'width') || 0);
        var height = Number(objectField(video, 'height') || 0);
        if (Math.max(width, height) < 3000)
            return false;

        var isHdr = objectField(video, 'isHdr') === true ||
            objectField(video, 'isDolbyVision') === true;
        var transfer = String(
            objectField(video, 'videoTransfer') ||
            objectField(video, 'transfer') ||
            objectField(video, 'colorimetry') ||
            ''
        );

        return isHdr || /pq|hlg|dolby|2084|bt2100/i.test(transfer);
    }

    function gstBaseUrl(hlsUrl) {
        var match = String(hlsUrl || '').match(/^(.*)\/master\.m3u8(?:\?.*)?$/i);
        return match ? match[1] : null;
    }

    function warmupRequest(url, responseType, callback) {
        var xhr = new XMLHttpRequest();
        var finished = false;

        function finish(success) {
            if (finished)
                return;

            finished = true;
            callback(success === true);
        }

        try {
            xhr.open('GET', url, true);
            xhr.timeout = 120000;
            if (responseType)
                xhr.responseType = responseType;
            xhr.setRequestHeader('Cache-Control', 'no-cache');
            xhr.onload = function () {
                finish(xhr.status >= 200 && xhr.status < 400);
            };
            xhr.onerror = function () { finish(false); };
            xhr.ontimeout = function () { finish(false); };
            xhr.onabort = function () { finish(false); };
            xhr.send();
        } catch (error) {
            finish(false);
        }
    }

    function warmupFirstSegment(hlsUrl, audioIndex, callback) {
        var base = gstBaseUrl(hlsUrl);
        if (!base) {
            callback(false);
            return;
        }

        var query = '?audio=' + encodeURIComponent(audioIndex || 0);

        // Prime the exact same task and audio track that hls.js will use. The
        // first 4K HDR fragment is then already in Lampac's disk cache when
        // the TV player starts, so a cold CPU encode cannot hit the short
        // WebView fragment timeout.
        warmupRequest(base + '/master.m3u8' + query, 'text', function (masterOk) {
            if (!masterOk) {
                callback(false);
                return;
            }

            warmupRequest(base + '/init.mp4' + query, 'arraybuffer', function (initOk) {
                if (!initOk) {
                    callback(false);
                    return;
                }

                warmupRequest(base + '/seg/0.m4s' + query, 'arraybuffer', callback);
            });
        });
    }

    function playWithWarmup(json, hlsUrl, audioIndex, play) {
        if (!isLargeHdrSource(json)) {
            play();
            return;
        }

        Lampa.Loading.start(function () { }, 'Chuẩn bị đoạn HDR 4K đầu tiên...');
        warmupFirstSegment(hlsUrl, audioIndex, function (success) {
            Lampa.Loading.stop();

            if (!success)
                console.log('GStreamer', '4K HDR warmup failed; letting hls.js retry');

            play();
        });
    }

    function audioHint(src) {
        var hint = {};

        function fromUrl(key) {
            var m = (src || '').match(new RegExp('[?&]' + key + '=([^&#]+)', 'i'));
            return m ? decodeURIComponent(m[1]) : '';
        }

        ['original_language', 'lang'].some(function (k) {
            var v = fromUrl(k);
            if (v) { hint.lang = v; return true; }
            return false;
        });
        ['tmdb_id', 'imdb_id', 'serial', 'stremio_id'].forEach(function (k) {
            var v = fromUrl(k);
            if (v) hint[k === 'stremio_id' ? 'stremio_id' : k] = v;
        });

        if (!hint.lang) {
            try {
                var activity = Lampa.Activity && Lampa.Activity.active ? Lampa.Activity.active() : null;
                var movie = (activity && (activity.movie || activity.card)) || {};
                if (movie.original_language) hint.lang = movie.original_language;
                if (movie.id && !hint.tmdb_id) hint.tmdb_id = String(movie.id);
                if (movie.imdb_id && !hint.imdb_id) hint.imdb_id = movie.imdb_id;
                if (hint.serial == null) hint.serial = movie.name || movie.first_air_date ? '1' : '0';
            } catch (e) {}
        }

        return hint;
    }

    // Chỉ dùng GStreamer khi Lampa dùng player trong ('inner' hoặc chưa đặt).
    // Nếu người dùng chọn player ngoài (Android player -> Just+/VLC/MX), KHÔNG được
    // cướp luồng: gọi e.abort() để Lampa đi tiếp đường external (Android.openPlayer).
    function isInnerPlayer(data) {
        try {
            // launch_player tường minh (runas / PlayerChoice / context menu)
            if (data && data.launch_player)
                return data.launch_player === 'lampa' || data.launch_player === 'inner';

            if (typeof Lampa === 'undefined' || !Lampa.Storage || typeof Lampa.Storage.field !== 'function')
                return true;
            var p = Lampa.Storage.field('player');
            return !p || p === 'inner';
        } catch (e) { return true; }
    }

    function handlePlayerStart(e) {
        if (!isInnerPlayer(e.data)) {
            console.log('GStreamer', 'skip: external player selected');
            return;
        }
        var trioUhd = !isMkvSource(e.data) && isTrioUhdSource(e.data);
        if (isMkvSource(e.data) || trioUhd) {
            if (e.data.url.indexOf('/gst/') != -1 || (!trioUhd && e.data.url.indexOf('.m3u8') != -1))
                return;

            e.abort()

            setTimeout(() => {
                Lampa.Player.close();

                Lampa.Loading.start(function () { }, 'Đang lấy danh sách audio...');

                var src = e.data.url.replace(/&(preload|stat|m3u)/g, '&play');

                var addAttempts = 0;

                function addSource() {
                    // 4K/HDR probe + first segment can take well over a minute.
                    // timeout la METHOD cua Lampa.Reguest (upstream 0d53bc73),
                    // gan property thi khong co tac dung.
                    var network = new Lampa.Reguest();
                    network.timeout(120000);

                    var addUrl = account('{localhost}/gst/add?linkencode=' + encodeURIComponent(Lampa.Base64.encode(src)));

                    // One-shot audio: work for every module. Prefer hints that
                    // the link itself carries; otherwise read the title from the
                    // Lampa activity (movie object has original_language + TMDB id).
                    var hint = audioHint(src);
                    ['lang', 'tmdb_id', 'imdb_id', 'serial', 'stremio_id'].forEach(function (key) {
                        if (hint[key]) addUrl += '&' + key + '=' + encodeURIComponent(hint[key]);
                    });

                    network.native(addUrl, function (response) {
                        Lampa.Loading.stop();

                        var json = typeof response === 'string' ? JSON.parse(response) : response;
                        if (!json || !json.id || !json.hls) {
                            Lampa.Noty.show('Không thể khởi động transcoding');
                            return;
                        }

                        // GStreamer may take long to produce a cold fragment.
                        tuneHlsTimeouts();

                        var tracks = json.probe && Array.isArray(json.probe.tracks)
                            ? json.probe.tracks
                            : [];

                        var items = tracks
                            .filter(function (track) {
                                return track && track.type === 'audio';
                            })
                            .map(function (track, index) {
                                return formatAudioItem(track, index);
                            });

                        var last_controller = Lampa.Controller.enabled().name

                        delete e.data.torrent_hash;
                        e.data.hls_type = 'hlsjs';
                        e.data.hls_manifest_timeout = 120000;
                        e.data.hls_retry_timeout = 120000;
                        e.data.hls_frag_timeout = 120000;
                        e.data.hls_frag_retry_timeout = 120000;

                        function startPlayback(item) {
                            var audioIndex = item ? item.audioIndex : 0;

                            e.data.url_orig = e.data.url
                            e.data.url = audioIndex
                                ? json.hls + '?audio=' + audioIndex
                                : json.hls;

                            playWithWarmup(json, e.data.url, audioIndex, function () {
                                Lampa.Player.play(e.data);
                                Lampa.Player.playlist(createPlaylist(e.data, audioIndex))
                                Lampa.Player.callback(function () {
                                    Lampa.Controller.toggle('modal')

                                    e.data.url = e.data.url_orig

                                    Lampa.PlayerPlaylist.get().forEach(function (p) {
                                        p.url = p.url_orig
                                    })
                                })
                                taskId = json.id;
                            });
                        }

                        // Hien menu chon audio khi co >= 1 track
                        // (user muon tu chon, khong tu dong).
                        // Chi tu chay khi khong thay track nao.
                        if (!items.length) {
                            startPlayback(items[0]);
                            return;
                        }

                        // One-shot: when the title's original language is known
                        // and a matching (non-commentary) track exists, show the
                        // picker but auto-pick that track after 5 s if the user
                        // does nothing. Choosing (or Back) cancels the timer.
                        var defaultItem = null;
                        if (typeof json.defaultAudio === 'number') {
                            for (var di = 0; di < items.length; di++) {
                                if (items[di].audioIndex === json.defaultAudio) { defaultItem = items[di]; break; }
                            }
                        }

                        var autoTimer = null;
                        var chosen = false;

                        function cancelAuto() {
                            if (autoTimer) {
                                clearTimeout(autoTimer);
                                autoTimer = null;
                            }
                        }

                        function choose(item) {
                            if (chosen) return;
                            chosen = true;
                            cancelAuto();
                            try { Lampa.Select.close(); } catch (e) {}
                            startPlayback(item);
                        }

                        Lampa.Select.show({
                            title: defaultItem ? 'Chọn audio (tự chọn sau 5 giây)' : 'Chọn audio',
                            items: items,
                            onSelect: function (item) {
                                choose(item);
                            },
                            onBack: function () {
                                cancelAuto();
                                Lampa.Controller.toggle(last_controller)
                            }
                        });

                        if (defaultItem) {
                            autoTimer = setTimeout(function () {
                                if (!chosen) choose(defaultItem);
                            }, 5000);

                            // Also cancel when the picker closes by another path.
                            try {
                                if (Lampa.Select.listener && Lampa.Select.listener.follow) {
                                    var closeHandler = function () {
                                        cancelAuto();
                                        try { Lampa.Select.listener.remove('close', closeHandler); } catch (e) {}
                                    };
                                    Lampa.Select.listener.follow('close', closeHandler);
                                }
                            } catch (e) {}
                        }
                    }, function (error) {
                        // The server returns 502 while it is still probing a slow
                        // source. Retry once instead of erroring immediately.
                        addAttempts++;
                        if (addAttempts < 2) {
                            Lampa.Loading.stop();
                            Lampa.Loading.start(function () { }, 'Đang chờ transcoding...');
                            setTimeout(addSource, 5000);
                            return;
                        }

                        Lampa.Loading.stop();
                        // Fail-safe: Lampa queues Loading.start calls, one stop may not clear the stacked overlay
                        setTimeout(function () { try { Lampa.Loading.stop(); } catch(e) {} }, 300);
                        Lampa.Noty.show('Không thể khởi động transcoding');
                    });
                }

                addSource();
            }, 10);
        }
    }

    function handlePlayerDestroy() {
        if (taskId != null) {
            var network = new Lampa.Reguest();
            network.timeout(5000);
            network.native('{localhost}/gst/remove?id=' + taskId, function (response) { }, function (error) { });
            taskId = null;
        }
    }

    function sendHeartbeat() {
        if (taskId != null) {
            var net = new Lampa.Reguest();
            net.native('{localhost}/gst/' + taskId + '/heartbeat', function () { }, function (error) { }, null, {
                dataType: 'text',
                timeout: 3000
            });
        }
    }

    function stopHeartbeat() {
        if (heartbeatTimer) {
            clearInterval(heartbeatTimer);
            heartbeatTimer = null;
        }
    }

    function handleVideoPause() {
        if (taskId == null)
            return;

        stopHeartbeat();
        heartbeatTimer = setInterval(sendHeartbeat, 1000 * 20);
    }

    function handleVideoPlay() {
        if (taskId != null)
            stopHeartbeat();
    }

    if (!window.lampac_transcoding_plugin) {
        window.lampac_transcoding_plugin = true;
        Lampa.Utils.putScriptAsync(["{localhost}/gst/tracks.js"]);

        Lampa.Player.listener.follow('create', handlePlayerStart);
        Lampa.Player.listener.follow('destroy', handlePlayerDestroy);
        Lampa.PlayerVideo.listener.follow('pause', handleVideoPause);
        Lampa.PlayerVideo.listener.follow('play', handleVideoPlay);
    }
})();