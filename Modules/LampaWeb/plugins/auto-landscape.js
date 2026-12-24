/*
 * Auto Landscape — tự xoay ngang khi vào player, trả lại dọc khi đóng.
 *
 * Trình duyệt di động (Opera/Chrome Android) chỉ cho phép
 * `screen.orientation.lock('landscape')` KHI trang đang fullscreen.
 * Nên plugin:
 *   1) Khi player mở (Lampa.Player.listener 'ready') → gọi requestFullscreen()
 *      (nếu chưa fullscreen, cần user-gesture đã có từ lần bấm play) rồi
 *      screen.orientation.lock('landscape') (+ tryLock cho Safari iOS).
 *   2) Khi player đóng ('destroy') → unlock + (chỉ unlock, giữ fullscreen nếu
 *      người dùng tự bật).
 *   3) Có setting "Tự xoay ngang khi phát" (mặc định BẬT).
 *
 * Không can thiệp khi đã ở landscape hoặc thiết bị TV/desktop.
 */
(function () {
  'use strict';

  if (window.lampac_auto_landscape_plugin) return;
  window.lampac_auto_landscape_plugin = true;

  var SETTING = 'lampac_auto_landscape';
  var locked = false;

  function log() {
    var a = ['[AutoLandscape]'].concat(Array.prototype.slice.call(arguments));
    try { console.log.apply(console, a); } catch (e) { }
  }

  function enabled() {
    if (!window.Lampa || !Lampa.Storage) return true;
    var v = Lampa.Storage.get(SETTING, 'true');
    return v !== false && v !== 'false' && v !== '0';
  }

  function isMobile() {
    try {
      if (window.Lampa && Lampa.Platform) {
        if (Lampa.Platform.is('tv') || Lampa.Platform.is('desktop')) return false;
        if (Lampa.Platform.is('android') || Lampa.Platform.is('ios') || Lampa.Platform.is('mobile')) return true;
      }
    } catch (e) { }
    return /Android|iPhone|iPad|iPod|Mobile/i.test(navigator.userAgent || '');
  }

  function isFullscreen() {
    return !!(document.fullscreenElement || document.webkitFullscreenElement ||
      document.mozFullScreenElement || document.msFullscreenElement);
  }

  function requestFs() {
    if (isFullscreen()) return Promise.resolve();
    var el = document.documentElement;
    var fn = el.requestFullscreen || el.webkitRequestFullscreen ||
      el.mozRequestFullScreen || el.msRequestFullscreen;
    if (!fn) return Promise.resolve();
    try {
      var r = fn.call(el);
      return r && r.then ? r.catch(function () { }) : Promise.resolve();
    } catch (e) { return Promise.resolve(); }
  }

  function lockLandscape() {
    if (!enabled() || !isMobile() || locked) return;

    var so = screen.orientation || screen.mozOrientation || screen.msOrientation;
    if (!so) return;

    // Đã ngang rồi thì khỏi lock (tránh nháy màn).
    if (window.innerWidth > window.innerHeight) { locked = true; return; }

    var doLock = function () {
      try {
        if (typeof so.lock === 'function') {
          var p = so.lock('landscape');
          if (p && p.then) {
            p.then(function () { locked = true; log('locked landscape'); })
              .catch(function (e) { log('lock failed:', e && e.message); });
          } else locked = true;
        } else if (typeof screen.lockOrientation === 'function') {
          screen.lockOrientation('landscape');
          locked = true;
        } else if (typeof screen.mozLockOrientation === 'function') {
          screen.mozLockOrientation('landscape');
          locked = true;
        } else {
          log('khong ho tro orientation lock');
        }
      } catch (e) {
        log('lock error:', e && e.message);
      }
    };

    // Lock yêu cầu fullscreen: gọi fullscreen trước.
    requestFs().then(function () { setTimeout(doLock, 50); });
  }

  function unlock() {
    if (!locked) return;
    locked = false;
    try {
      var so = screen.orientation || screen.mozOrientation || screen.msOrientation;
      if (so && typeof so.unlock === 'function') so.unlock();
      else if (typeof screen.unlockOrientation === 'function') screen.unlockOrientation();
      log('unlocked');
    } catch (e) { }
  }

  function installSetting() {
    if (!window.Lampa || !Lampa.SettingsApi || window.lampac_auto_landscape_setting) return;
    window.lampac_auto_landscape_setting = true;
    // Dùng chung component 'fasthide' ("Ẩn control nhanh") nếu plugin đó có
    // mặt — để bật/tắt cạnh nhau trong Cài đặt > Ẩn control nhanh.
    // Nếu fasthide chưa kịp tạo component (thứ tự nạp plugin khác nhau) thì
    // tự tạo (addComponent idempotent theo tên component).
    try {
      Lampa.SettingsApi.addComponent({
        component: 'fasthide',
        name: 'Ẩn control nhanh',
        icon: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><circle cx="12" cy="12" r="9"/><path d="M12 7v5l3 3"/></svg>'
      });
    } catch (e) { }

    Lampa.SettingsApi.addParam({
      component: 'fasthide',
      param: { name: SETTING, type: 'trigger', values: '', default: true },
      field: {
        name: 'Tự xoay ngang khi phát',
        description: 'Vào player là tự xoay landscape (cần fullscreen trên browser di động). Đóng player → trả lại dọc.'
      },
      onChange: function () { }
    });
  }

  function hookPlayer() {
    if (!window.Lampa || !Lampa.Player || !Lampa.Player.listener ||
      typeof Lampa.Player.listener.follow !== 'function') return false;

    Lampa.Player.listener.follow('ready', function () {
      setTimeout(lockLandscape, 100);
    });
    Lampa.Player.listener.follow('destroy', function () {
      unlock();
    });
    return true;
  }

  function start() {
    if (start.done) return;
    if (!hookPlayer()) { setTimeout(start, 500); return; }
    start.done = true;
    installSetting();
    log('plugin ready');
  }

  function waitForLampa() {
    if (typeof Lampa === 'undefined' || !Lampa.Player) {
      setTimeout(waitForLampa, 300);
      return;
    }
    if (window.appready) { start(); return; }
    Lampa.Listener.follow('app', function (e) { if (e.type === 'ready') start(); });
    setTimeout(function check() {
      if (!window.appready) { setTimeout(check, 500); return; }
      start();
    }, 500);
  }

  waitForLampa();
})();
