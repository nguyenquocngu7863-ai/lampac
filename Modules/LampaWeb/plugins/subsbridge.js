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
    var out = [];
    for (var i = 0; i < subs.length && out.length < 4; i++) {
      if (subs[i] && isHttp(subs[i].url)) out.push(subs[i]);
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
  function openBridge(videoUrl, subUrl, subList) {
    var u = 'lampacbridge://play?url=' + encodeURIComponent(videoUrl);
    var list = (subList && subList.length) ? subList : (subUrl ? [{ url: subUrl }] : []);
    if (list.length) {
      u += '&sub=' + list.map(function (x) { return encodeURIComponent(x.url || x); }).join('|');
    }
    if (lastPlay && lastPlay.movie && lastPlay.movie.title)
      u += '&title=' + encodeURIComponent(lastPlay.movie.title);

    // WebView chặn location.href tới scheme lạ (lampacbridge://) → mở bằng Android Intent cho
    // đúng package bridge (top.rootu.lampacbridge). Dùng Android.openBrowser nếu nó thực thi
    // được intent; nếu không thì thử window.open _system, anchor _system, rồi location.href.
    try {
      var android = (typeof Lampa !== 'undefined' && Lampa.Android) ||
        (typeof window !== 'undefined' && window.Android) || null;
      if (android && typeof android.openBrowser === 'function') {
        android.openBrowser(u);
        return u;
      }
    } catch (e) { log('openBrowser error', e && e.message); }

    try {
      var w = window.open(u, '_system');
      if (w) { log('opened via window.open _system'); return u; }
    } catch (e) {}

    try {
      var a = document.createElement('a');
      a.href = u;
      a.target = '_system';
      a.style.display = 'none';
      document.body.appendChild(a);
      a.click();
      setTimeout(function () { try { a.remove(); } catch (e) {} }, 500);
      return u;
    } catch (e) {}

    try { window.location.href = u; } catch (e) {}
    return u;
  }

  function openMx(videoUrl, subUrl, subList) {
    // Ưu tiên bridge APK nếu đã cài; nếu không thì intent trực tiếp MX (không sub).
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
    lastPlay = { url: videoUrl, movie: movie, mode: mode };

    var launch = function (subUrl, subList) {
      if (mode === 'mx') openMx(videoUrl, subUrl, subList);
      else openVlc(videoUrl, subUrl, subList);
    };

    if (!subsEnabled) { launch(null, null); return true; }

    // Không chờ /subs.json: mở bridge/player ngay (sub tải nền nếu có).
    // Nếu mạng chậm, player vẫn mở đúng lúc, không bị "đơ".
    var opened = false;
    var openOnce = function (subUrl, subs) {
      if (opened) return;
      opened = true;
      launch(subUrl, subs);
      log('external', mode, subs ? subs.length : 0, 'subs; sub=', subUrl ? subUrl.slice(0, 80) : 'none');
    };

    // mở ngay sau ~250ms để gom sub nhanh (đa số <1s) — nếu chưa xong vẫn mở không sub.
    var timer = setTimeout(function () { openOnce(null, null); }, 250);

    loadSubs(movie, data, function (subs) {
      subs = keepSubsShort(subs || []);
      var best = pickBest(subs);
      var subUrl = buildSubUrl(best);

      try {
        window.__subsbridgeSubList = subs;
        Lampa.Storage.set('subsbridge_last', JSON.stringify({
          url: videoUrl,
          movie: movie ? { title: movie.title, imdb_id: movie.imdb_id, tmdb_id: movie.tmdb_id } : null,
          best: best,
          sub: subUrl,
          subs: subs
        }));
      } catch (e) {}

      if (!opened) {
        clearTimeout(timer);
        openOnce(subUrl, subs);
      }
    });

    return true;
  }

  /* ── hook Player.play ── */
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
