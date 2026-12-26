/*
 * SubsBridge (client) — tùy chọn "Phát bằng player ngoài" trong Cài đặt > Trình phát.
 *
 * Khi bật: mọi lần Lampa.Player.play() sẽ KHÔNG mở player trong WebView (hls.js/gst)
 * mà mở link gốc bằng VLC/MX Player qua Android Intent, kèm URL phụ đề đã gom từ
 * nhà cung cấp của lampac (AIOStreams / SubDL / SubSource) qua /subs.json.
 *
 * Không sửa gì trong GStreamer: plugin này chỉ thay đường phát ở client.
 */
(function () {
  'use strict';

  if (window.__lampacSubsBridge) return;
  window.__lampacSubsBridge = true;

  var SET_PLAYER = 'subsbridge_external'; // off | vlc | mx
  var SET_SUBTITLE = 'subsbridge_sub';     // on | off
  var SERVER = detectServerOrigin();
  var lastPlay = null;

  var MX_PACKAGE = 'com.mxtech.videoplayer.ad';

  function log() {
    var args = ['[SubsBridge]'].concat(Array.prototype.slice.call(arguments));
    try { console.log.apply(console, args); } catch (e) {}
  }

  function detectServerOrigin() {
    try {
      var scripts = document.getElementsByTagName('script');
      for (var i = scripts.length - 1; i >= 0; i--) {
        var s = scripts[i].src || '';
        var m = /(https?:\/\/[^\/]+)\//.exec(s);
        if (m) return m[1];
      }
    } catch (e) {}
    try {
      if (window.location && /^https?:$/i.test(window.location.protocol))
        return window.location.origin;
    } catch (e) {}
    return '';
  }

  function storeGet(key, fallback) {
    try {
      var v = Lampa.Storage.get(key, fallback);
      return (v === undefined || v === null || v === '') ? fallback : v;
    } catch (e) { return fallback; }
  }

  function isHttp(v) { return typeof v === 'string' && /^https?:\/\//i.test(v.trim()); }

  /* ── settings ── */
  function installSettings() {
    if (!Lampa.SettingsApi) return;

    Lampa.SettingsApi.addParam({
      component: 'player',
      param: {
        name: SET_PLAYER,
        type: 'select',
        values: {
          off: 'Tắt',
          vlc: 'VLC',
          mx: 'MX Player'
        },
        default: 'off'
      },
      field: {
        name: 'Phát bằng player ngoài',
        description: 'Mở phim qua VLC/MX Player (Android Intent) kèm phụ đề lampac tìm được, không dùng player trong app.'
      }
    });

    Lampa.SettingsApi.addParam({
      component: 'player',
      param: {
        name: SET_SUBTITLE,
        type: 'select',
        values: { on: 'Bật', off: 'Tắt' },
        default: 'on'
      },
      field: {
        name: 'Gửi phụ đề sang player ngoài',
        description: 'Gom phụ đề từ AIOStreams/SubDL/SubSource và kèm vào link phát cho VLC/MX.'
      }
    });
  }

  /* ── movie info helpers ── */
  function movieFromPlay(data) {
    if (!data || typeof data !== 'object') return null;
    if (data.movie) return data.movie;
    if (data.item && typeof data.item === 'object') return data.item;
    return data;
  }

  function buildSubsQuery(movie, data) {
    var src = movie || {};
    var d = data || {};
    var parts = [];
    function push(k, v) { if (v !== undefined && v !== null && v !== '') parts.push(k + '=' + encodeURIComponent(v)); }

    var imdb = src.imdb_id || (src.external_ids && src.external_ids.imdb_id) || d.imdb_id || '';
    if (/^tt\d+/i.test(imdb)) push('imdb_id', imdb);
    if (src.tmdb_id) push('tmdb_id', src.tmdb_id);
    if (src.id && /^tt\d+/i.test(src.id)) push('stremio_id', src.id);
    if (d.id && /^tt\d+/i.test(d.id)) push('stremio_id', d.id);

    var serial = src.serial || (src.number_of_seasons ? 1 : 0) || d.serial || 0;
    if (serial) push('serial', 1);
    if (src.season || d.season) push('s', src.season || d.season);
    if (src.episode || d.episode) push('e', src.episode || d.episode);
    if (src.title || d.title) push('q', src.title || d.title);
    return parts.join('&');
  }

  /* ── fetch subtitles list from bridge ── */
  function loadSubs(movie, data, callback) {
    var q = buildSubsQuery(movie, data);
    if (!SERVER || !q) { callback([]); return; }

    var xhr = new XMLHttpRequest();
    xhr.open('GET', SERVER + '/subs.json?' + q + '&lang=vi,en', true);
    xhr.timeout = 15000;
    xhr.onload = function () {
      var subs = [];
      if (xhr.status >= 200 && xhr.status < 300) {
        try {
          var json = JSON.parse(xhr.responseText);
          if (json && Array.isArray(json.subtitles)) subs = json.subtitles;
        } catch (e) {}
      }
      callback(subs);
    };
    xhr.onerror = xhr.ontimeout = function () { callback([]); };
    xhr.send();
  }

  function pickBest(subs) {
    if (!subs || !subs.length) return null;
    var prefer = ['vi', 'vie', 'vietnamese', 'en', 'eng', 'english'];
    for (var p = 0; p < prefer.length; p++) {
      for (var i = 0; i < subs.length; i++) {
        if (String(subs[i].lang || '').toLowerCase().indexOf(prefer[p]) >= 0)
          return subs[i];
      }
    }
    return subs[0];
  }

  function keepSubsShort(subs) {
    // Gửi TẤT CẢ sub (vi trước) — không giới hạn.
    var sorted = (subs || []).slice().sort(function (a, b) {
      var av = /^v[ie]/i.test(String(a.lang || '')) ? 0 : 1;
      var bv = /^v[ie]/i.test(String(b.lang || '')) ? 0 : 1;
      return av - bv;
    });
    var out = [];
    for (var i = 0; i < sorted.length; i++) {
      if (sorted[i] && isHttp(sorted[i].url)) out.push(sorted[i]);
    }
    return out;
  }

  /* ── external player intents ── */
  function buildSubUrl(best) {
    if (!best || !isHttp(best.url)) return null;
    if (!SERVER) return best.url;
    return SERVER + '/subs/file?u=' + encodeURIComponent(best.url) +
      '&lang=' + encodeURIComponent(best.lang || 'und') + '&fmt=vtt';
  }

  function openVlc(videoUrl, subUrl, subList) {
    // Đi qua bridge APK (sub gắn bằng file cùng tên) nếu đã cài; nếu chưa thì vlc:// thuần.
    try {
      var u = openBridge(videoUrl, subUrl, subList || window.__subsbridgeSubList || null);
      if (u) return u;
    } catch (e) {}
    var scheme = 'vlc://' + videoUrl;
    window.location.href = scheme;
    return scheme;
  }

  /* ── LampacBridge APK: /lampacbridge.apk ──
   * Scheme: lampacbridge://play?url=<video>&sub=<sub1>|<sub2>|...&title=<ten>
   * Bridge tải sub về thư mục app rồi mở video bằng MX/VLC kèm sub. */
  function buildBridgeQuery(videoUrl, subUrl, subList) {
    var u = 'url=' + encodeURIComponent(videoUrl);
    var list = (subList && subList.length) ? subList : (subUrl ? [{ url: subUrl }] : []);
    if (list.length) {
      var urls = [];
      for (var i = 0; i < list.length; i++) {
        var raw = list[i] && (list[i].url || list[i]);
        if (!isHttp(raw)) continue;
        // nếu đã là url /subs/file thì giữ; còn origin url thì bọc qua /subs/file (server đã chuẩn hóa vtt)
        if (raw.indexOf('/subs/file') >= 0) urls.push(raw);
        else if (SERVER) urls.push(SERVER + '/subs/file?u=' + encodeURIComponent(raw) + '&lang=' + encodeURIComponent(list[i].lang || 'und') + '&fmt=vtt');
        else urls.push(raw);
      }
      if (urls.length) u += '&sub=' + urls.map(encodeURIComponent).join('|');
    }
    if (lastPlay && lastPlay.movie && lastPlay.movie.title)
      u += '&title=' + encodeURIComponent(lastPlay.movie.title);
    return u;
  }

  function openBridge(videoUrl, subUrl, subList) {
    var q = buildBridgeQuery(videoUrl, subUrl, subList);

    // Trình duyệt Android (Opera/Chrome): intent:// được chuyển sang Intent hệ thống.
    // Không dùng AndroidJS/Android.openBrowser (chỉ có trong APK Lampa).
    var intent = 'intent://play?' + q +
      '#Intent;scheme=lampacbridge;package=top.rootu.lampacbridge;end';
    log('open intent', intent.slice(0, 120));

    try {
      var a = document.createElement('a');
      a.href = intent;
      a.style.display = 'none';
      document.body.appendChild(a);
      a.click();
      setTimeout(function () { try { a.remove(); } catch (e) {} }, 500);
      return intent;
    } catch (e) {
      log('intent anchor error', e && e.message);
    }

    try { window.location.href = intent; } catch (e) {}
    return intent;
  }

  function openMx(videoUrl, subUrl, subList) {
    try {
      var list = subList || window.__subsbridgeSubList || null;
      var u = openBridge(videoUrl, subUrl, list);
      log('open bridge', u.slice(0, 140));
      return u;
    } catch (e) { log('openBridge error', e && e.message); }
    return null;
  }

  function playExternal(mode, data) {
    if (!isHttp(data && data.url)) return false;

    var videoUrl = data.url;
    var movie = movieFromPlay(data);
    var subsEnabled = storeGet(SET_SUBTITLE, 'on') !== 'off';
    // phim mới → xoá tracks cũ của StremioSub (nếu không sẽ gắn sub phim trước)
    if (lastPlay && lastPlay.url !== videoUrl) {
      capturedTracks = [];
      window.__subsbridgeTracks = [];
    }
    lastPlay = { url: videoUrl, movie: movie, mode: mode };

    var launch = function (subUrl, subList) {
      if (mode === 'mx') openMx(videoUrl, subUrl, subList);
      else openVlc(videoUrl, subUrl, subList);
    };

    if (!subsEnabled) { launch(null, null); return true; }

    // Ưu tiên tracks đã được StremioSub/SubSense bắt (blob: URLs) — không tự gọi /subs.json.
    var tracks = trackUrls();

    var opened = false;
    var openOnce = function (subList) {
      if (opened) return;
      opened = true;
      var best = pickBest(subList || []);
      var subUrl = best ? buildSubUrl(best) : null;
      launch(subUrl, subList || []);
      log('external', mode, (subList || []).length, 'subs; best=', best ? best.lang : 'none', videoUrl.slice(0, 80));
    };

    if (tracks.length) {
      // StremioSub đã có tracks rồi → mở ngay với tracks, không chờ gì
      openOnce(tracks);
      return true;
    }

    // Chưa có tracks: chờ StremioSub tải (nó gọi Player.subtitles sau khi Player.play)
    // → uploadBlobs đẩy blob lên /subs/upload → trackUrls() có http URL.
    // Chờ tối đa 4s; có URL thì mở ngay, hết giờ mở không sub (không treo).
    var done = false;
    var finish = function (list) {
      if (done) return;
      done = true;
      clearInterval(poll); clearTimeout(timer);
      openOnce(list || []);
    };
    var timer = setTimeout(function () { finish(trackUrls()); }, 4000);
    var poll = setInterval(function () {
      var t = trackUrls();
      if (t.length) finish(t);
    }, 100);

    return true;
  }

  /* ── hook Player.subtitles — bắt tracks từ StremioSub/SubSense ── */
  var capturedTracks = [];

  function hookSubtitles() {
    if (!Lampa.Player || typeof Lampa.Player.subtitles !== 'function' || Lampa.Player.subtitles.__sbSubWrapped) return;
    var orig = Lampa.Player.subtitles;
    Lampa.Player.subtitles = function (tracks) {
      try {
        if (Array.isArray(tracks) && tracks.length) {
          capturedTracks = tracks.slice();
          window.__subsbridgeTracks = capturedTracks;
          log('captured', tracks.length, 'tracks from subtitle plugin', String(tracks[0] && tracks[0].url).slice(0, 30));
          // Blob URL không thể gửi sang bridge APK (khác process/nguồn) → đẩy text lên server,
          // nhận lại URL http để bridge tải.
          uploadBlobs(capturedTracks);
        }
      } catch (e) { log('hookSubtitles error', e && e.message); }
      return orig.apply(this, arguments);
    };
    Lampa.Player.subtitles.__sbSubWrapped = true;
  }

  // Fetch blob: URL (same page) → POST /subs/upload → trả URL http (server lưu vtt/srt)
  function uploadTrack(track, done) {
    if (!track || !track.url) { done(null); return; }
    if (/^https?:\/\//i.test(track.url)) { done(track.url); return; }
    if (!/^blob:/i.test(track.url) && !/^data:/i.test(track.url)) { done(null); return; }
    try {
      var xhr = new XMLHttpRequest();
      xhr.open('GET', track.url, true);
      xhr.responseType = 'text';
      xhr.timeout = 15000;
      xhr.onload = function () {
        if (!xhr.responseText) { done(null); return; }
        try {
          var up = new XMLHttpRequest();
          up.open('POST', SERVER + '/subs/upload', true);
          up.timeout = 20000;
          up.onload = function () {
            try {
              var j = JSON.parse(up.responseText);
              done(j && j.url ? j.url : null);
            } catch (e) { done(null); }
          };
          up.onerror = function () { done(null); };
          up.send(JSON.stringify({
            text: xhr.responseText,
            lang: track.language || track.lang || 'vi',
            label: track.label || track.name || ''
          }));
        } catch (e) { done(null); }
      };
      xhr.onerror = function () { done(null); };
      xhr.ontimeout = function () { done(null); };
      xhr.send();
    } catch (e) { done(null); }
  }

  // Upload toàn bộ tracks blob lên server để có URL http; cập nhật lại track.url
  function uploadBlobs(tracks) {
    if (!SERVER || !Array.isArray(tracks) || !tracks.length) return;
    for (var i = 0; i < tracks.length; i++) {
      (function (idx) {
        var t = tracks[idx];
        uploadTrack(t, function (httpUrl) {
          if (httpUrl) {
            t.url = httpUrl;
            t.__sbUploaded = true;
            log('uploaded sub', idx, String(httpUrl).slice(0, 60));
            // nếu đã mở bridge trước đó với blob → thử cập nhật (không bắt buộc)
          } else {
            log('upload sub failed', idx);
          }
        });
      })(i);
    }
  }

  // lấy danh sách URL sub từ tracks đã bắt được (blob: hoặc http)
  function trackUrls() {
    var out = [];
    var src = (window.__subsbridgeTracks || capturedTracks || []);
    for (var i = 0; i < src.length; i++) {
      var t = src[i];
      if (t && t.url && /^https?:\/\//i.test(t.url)) {
        out.push({ url: t.url, lang: t.language || t.lang || 'und', label: t.label || t.name || '' });
      }
    }
    return out;
  }

  /* ── hook Player.play ── */
  // Trong chế độ external, Lampa core không chạy launch() → Lampa.Player.opened() luôn false
  // → StremioSub's tryAttach() thấy player chưa mở nên KHÔNG gọi Player.subtitles().
  // Giả lập "opened" khi external mode để StremioSub dám gắn tracks (hookSubtitles bắt lại).
  function hookOpened() {
    if (!Lampa.Player || typeof Lampa.Player.opened !== 'function' || Lampa.Player.opened.__sbOpened) return;
    var origOpened = Lampa.Player.opened;
    Lampa.Player.opened = function () {
      try {
        var mode = storeGet(SET_PLAYER, 'off');
        if ((mode === 'vlc' || mode === 'mx') && lastPlay) return true;
      } catch (e) {}
      return origOpened.apply(this, arguments);
    };
    Lampa.Player.opened.__sbOpened = true;
  }

  function hookPlay() {
    if (!Lampa.Player || typeof Lampa.Player.play !== 'function' || Lampa.Player.play.__sbWrapped) return;
    var orig = Lampa.Player.play;
    Lampa.Player.play = function (data) {
      try {
        var mode = storeGet(SET_PLAYER, 'off');
        if ((mode === 'vlc' || mode === 'mx') && data && isHttp(data.url || data.url_orig)) {
          if (playExternal(mode, data)) return;
        }
      } catch (e) { log('hook error', e && e.message); }

      return orig.apply(this, arguments);
    };
    Lampa.Player.play.__sbWrapped = true;
  }

  function start() {
    if (start.done) return;
    start.done = true;
    installSettings();
    hookOpened();
    hookSubtitles();
    hookPlay();
    log('ready');
  }

  function waitForLampa() {
    if (typeof Lampa === 'undefined' || !Lampa.Player || !Lampa.Storage) {
      setTimeout(waitForLampa, 300);
      return;
    }
    if (window.appready) { start(); return; }
    if (Lampa.Listener) {
      Lampa.Listener.follow('app', function (e) { if (e && e.type === 'ready') start(); });
    }
    setTimeout(function check() {
      if (!window.appready) { setTimeout(check, 500); return; }
      start();
    }, 500);
  }

  waitForLampa();
})();
