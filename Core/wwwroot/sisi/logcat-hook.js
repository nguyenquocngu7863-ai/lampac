// logcat-hook.js — day log cua app (WebView) ve Lampac de agent doc truc tiep.
// Hook: console.*, window.onerror, unhandledrejection, Lampa.Player.play,
// va moi su kien cua <video> (loadstart/error/playing/waiting/stalled).
// Doc: curl -s 'http://127.0.0.1:9118/logcat?lines=300'
(function () {
  'use strict';

  var Q = [], TIMER = null;

  function send(text) {
    try {
      var url = '/logcat?s=' + encodeURIComponent(text.slice(0, 1800));
      fetch(url, { keepalive: true }).catch(function () { });
    } catch (e) { }
  }

  function flush() {
    TIMER = null;
    if (!Q.length) return;
    var part = Q.splice(0, 4).join(' || ');
    send(part);
    if (Q.length && !TIMER) TIMER = setTimeout(flush, 600);
  }

  function str(a) {
    if (typeof a === 'string') return a;
    try { return JSON.stringify(a); } catch (e) { return String(a); }
  }

  function push(level, args) {
    try {
      var s = Array.prototype.map.call(args, str).join(' ');
      if (s.indexOf('/logcat') >= 0) return;   // tranh tu log vong lap
      Q.push(level + ': ' + s.slice(0, 600));
      if (Q.length >= 4) flush();
      else if (!TIMER) TIMER = setTimeout(flush, 1000);
    } catch (e) { }
  }

  ['log', 'info', 'warn', 'error'].forEach(function (k) {
    var orig = console[k] ? console[k].bind(console) : function () { };
    console[k] = function () { push(k, arguments); orig.apply(null, arguments); };
  });

  window.addEventListener('error', function (e) {
    push('onerror', [(e.message || '') + ' @' + (e.filename || '') + ':' + (e.lineno || '')]);
  }, true);

  window.addEventListener('unhandledrejection', function (e) {
    push('reject', [String(e.reason)]);
  });

  function vinfo(v) {
    return JSON.stringify({
      src: (v.currentSrc || v.src || '').slice(0, 350),
      rs: v.readyState, ns: v.networkState, t: Math.round(v.currentTime * 10) / 10,
      d: isFinite(v.duration) ? Math.round(v.duration) : null,
      err: v.error ? { c: v.error.code, m: v.error.message } : null
    });
  }

  ['loadstart', 'error', 'playing', 'waiting', 'stalled', 'ended'].forEach(function (ev) {
    document.addEventListener(ev, function (e) {
      if (e.target && e.target.tagName === 'VIDEO') push('video.' + ev, [vinfo(e.target)]);
    }, true);
  });

  // Bat du lieu player nhan duoc (Lampa.Player.play) — day la thu quyet dinh.
  var tries = 0;
  var iv = setInterval(function () {
    if (++tries > 180) { clearInterval(iv); return; }
    if (window.Lampa && Lampa.Player && typeof Lampa.Player.play === 'function' && !Lampa.Player.__logcat) {
      var orig = Lampa.Player.play;
      Lampa.Player.play = function (d) {
        try { push('Player.play', [JSON.stringify(d).slice(0, 900)]); } catch (e) { }
        return orig.apply(this, arguments);
      };
      Lampa.Player.__logcat = true;
      clearInterval(iv);
    }
  }, 1000);

  push('boot', ['logcat-hook ready ' + location.href.slice(0, 160)]);
})();
