/*
 * PlayerChoice — chọn đường phát riêng cho Online và SISI.
 *
 *  - SISI  → "player_lampac"  : mở bằng player Lampa (WebView)
 *  - Online → "player_android" : mở bằng player Android (VLC/Just+ qua AndroidJS)
 *
 * Cơ chế: bọc Lampa.Player.play, đọc component của activity đang mở
 * (sisi_* / sisi_view_* vs lampac) rồi gắn `launch_player` cho đúng phần
 * cần đổi. Lampa gốc chỉ áp `launch_player` từ Lampa.Player.runas (biến cục bộ
 * của player), nên plugin vừa gọi runas vừa ghi data.launch_player để chắc ăn.
 *
 * Không sửa app.min.js; plugin chỉ áp cho 2 khu vực trên, các nơi khác giữ
 * đúng cài đặt "Trình phát" của Lampa.
 */
(function () {
  'use strict';

  if (window.lampac_player_choice_plugin) return;
  window.lampac_player_choice_plugin = true;

  var SET_ONLINE = 'playerchoice_online'; // android | lampa | default
  var SET_SISI = 'playerchoice_sisi';     // android | lampa | default
  var PLUGIN_TAG = 'playerchoice';
  var CONTEXT_TTL = 15000;                // cửa sổ hợp lệ của phiên phát

  function log() {
    var a = ['[PlayerChoice]'].concat(Array.prototype.slice.call(arguments));
    try { console.log.apply(console, a); } catch (e) { }
  }

  function storageGet(key, fallback) {
    try {
      var v = Lampa.Storage.get(key, fallback);
      return (v === undefined || v === null || v === '') ? fallback : v;
    } catch (e) { return fallback; }
  }

  /* ── Cài đặt trong Lampa > Trình phát ── */
  function addSettings() {
    try {
      if (!Lampa.SettingsApi || !Lampa.SettingsApi.addParam) return;

      Lampa.SettingsApi.addParam({
        component: 'player',
        param: {
          name: SET_ONLINE,
          type: 'select',
          values: {
            default: 'Mặc định của Lampa',
            android: 'Player Android',
            lampa: 'Player Lampa'
          },
          default: 'default'
        },
        field: {
          name: 'Player cho Online',
          description: 'Trình phát dùng khi bấm phát trong Online. Mặc định theo cài đặt "Loại trình phát" của Lampa.'
        }
      });

      Lampa.SettingsApi.addParam({
        component: 'player',
        param: {
          name: SET_SISI,
          type: 'select',
          values: {
            default: 'Mặc định của Lampa',
            lampa: 'Player Lampa',
            android: 'Player Android'
          },
          default: 'default'
        },
        field: {
          name: 'Player cho SISI',
          description: 'Trình phát dùng khi bấm phát trong SISI. Mặc định theo cài đặt "Loại trình phát" của Lampa.'
        }
      });
    } catch (e) {
      log('settings error', e && e.message);
    }
  }

  /* ── Nhận diện khu vực đang mở ── */
  function activeComponent() {
    try {
      var act = Lampa.Activity && Lampa.Activity.active ? Lampa.Activity.active() : null;
      return act && act.component ? String(act.component) : '';
    } catch (e) { return ''; }
  }

  // Trả 'sisi' | 'online' | '' theo component đang mở
  function areaFrom(comp) {
    if (!comp) return '';
    if (comp.indexOf('sisi_') === 0 || comp === 'sisi') return 'sisi';
    if (comp === 'lampac') return 'online';
    return '';
  }

  // Ghi nhận khu vực lúc phát (sisi_* → SISI, lampac → Online) và nhớ tạm
  // cho các đường play không đứng trong activity (callback/resolve trễ).
  var ctx = null; // { area, at }

  function rememberArea() {
    var a = areaFrom(activeComponent());
    if (a) ctx = { area: a, at: Date.now() };
    return a;
  }

  function currentArea() {
    var a = areaFrom(activeComponent());
    if (a) return a;
    if (ctx && Date.now() - ctx.at < CONTEXT_TTL) return ctx.area;
    return '';
  }

  // Tên selector trong Storage: ưu tiên playerchoice_<area>, thiếu thì 'default'
  function getChoice(area) {
    var key = area === 'sisi' ? SET_SISI : (area === 'online' ? SET_ONLINE : '');
    if (!key) return 'default';
    var v = storageGet(key, 'default');
    if (v !== 'android' && v !== 'lampa') v = 'default';
    return v;
  }

  // Lampa chỉ có 2 cửa: 'inner' = player Lampa (WebView), 'android' = player ngoài (AndroidJS)
  function applyChoice(data, area) {
    if (!data || typeof data !== 'object') return data;
    var choice = getChoice(area);
    if (choice === 'default') return data;

    var wantAndroid = choice === 'android';

    if (!wantAndroid) {
      // Ép mở player Lampa dù 'player' đang là android
      try {
        if (Lampa.Player && typeof Lampa.Player.runas === 'function')
          Lampa.Player.runas('lampa');
      } catch (e) { }
      data.launch_player = 'lampa';
    } else {
      try {
        if (Lampa.Player && typeof Lampa.Player.runas === 'function')
          Lampa.Player.runas('android');
      } catch (e) { }
      data.launch_player = 'android';
    }
    log('play', area, '->', choice);
    return data;
  }

  function hookPlayer() {
    if (typeof Lampa === 'undefined' || !Lampa.Player || typeof Lampa.Player.play !== 'function')
      return false;
    if (Lampa.Player.play.__playerChoiceWrapped) return true;

    var orig = Lampa.Player.play;

    Lampa.Player.play = function (data) {
      try {
        if (data && typeof data === 'object' && !data.__playerChoice) {
          var area = currentArea();
          if (area) {
            data.__playerChoice = area;
            applyChoice(data, area);
          }
        }
      } catch (e) {
        log('hook error', e && e.message);
      }
      return orig.apply(this, arguments);
    };

    Lampa.Player.play.__playerChoiceWrapped = true;
    return true;
  }

  // Playlist nhiều tập: mỗi item có thể là url tĩnh hoặc hàm resolve (Online).
  // Bọc entry.url để khi item kế tiếp được chọn vẫn gắn đúng khu vực.
  function hookPlaylist() {
    if (typeof Lampa === 'undefined' || !Lampa.Player || typeof Lampa.Player.playlist !== 'function')
      return false;
    if (Lampa.Player.playlist.__playerChoiceWrapped) return true;

    var orig = Lampa.Player.playlist;

    Lampa.Player.playlist = function (list) {
      try {
        if (list && typeof list.length === 'number') {
          for (var i = 0; i < list.length; i++) {
            var item = list[i];
            if (!item || typeof item !== 'object' || item.__playerChoice) continue;
            var area = currentArea();
            if (area) {
              item.__playerChoice = area;
              applyChoice(item, area);
            }
          }
        }
      } catch (e) {
        log('playlist hook error', e && e.message);
      }
      return orig.apply(this, arguments);
    };

    Lampa.Player.playlist.__playerChoiceWrapped = true;
    return true;
  }

  /* ── Khởi động: đăng ký hook khi Lampa sẵn sàng ── */
  function start() {
    if (!window.Lampa || !Lampa.Player || typeof Lampa.Player.play !== 'function') {
      setTimeout(start, 400);
      return;
    }
    addSettings();
    hookPlayer();
    hookPlaylist();
    log('plugin ready');
  }

  // Lùi lại nếu Lampa chưa nạp xong
  if (window.appready) {
    start();
  } else {
    try {
      Lampa.Listener.follow('ready', function (e) {
        if (e && e.type === 'ready') start();
      });
    } catch (e) { }
    // fallback: đợi vài nhịp
    var tries = 0;
    var timer = setInterval(function () {
      if (window.Lampa && Lampa.Player && typeof Lampa.Player.play === 'function') {
        clearInterval(timer);
        start();
      } else if (++tries > 50) {
        clearInterval(timer);
      }
    }, 400);
  }
})();
