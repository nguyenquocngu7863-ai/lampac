/* JavdbEpPick — popup chọn nguồn torrent (seed + dung lượng) cho module JavDB.
 *
 * MÓC Ở `Lampa.Player.play`: SISI luôn gọi Lampa.Player.play(element) với
 * element.quality = { "<nhãn>": "<url>" } (server dựng từ dict qualitys của
 * /javdb/vidosik). Không có popup server-side trước player, nên phải chặn ở đây.
 *
 * Luồng: bấm phim → vidosik trả mỗi torrent 1 dòng (`1. FHD · 159 seed · 5.7 GiB`)
 * → popup Lampa.Select → chọn dòng nào phát link dòng đó; Back phát dòng đầu.
 * Chỉ đụng tới URL có /javdb/video nên module khác không bị ảnh hưởng.
 */
(function() {
  'use strict';

  if (window.__javdbEpPickLoaded) return;
  window.__javdbEpPickLoaded = true;

  var JAVDB_PATH = '/javdb/video';

  function log() {
    var args = ['[JavdbEpPick]'].concat(Array.prototype.slice.call(arguments));
    try { console.log.apply(console, args); } catch (e) {}
  }

  function isJavdbUrl(url) {
    return typeof url === 'string' && url.indexOf(JAVDB_PATH) !== -1;
  }

  // Trả về [{title, url}] khi data.quality là dict >= 2 nguồn JavDB, ngược lại null.
  function qualityItems(data) {
    if (!data || typeof data !== 'object') return null;

    var quality = data.quality;
    if (!quality || typeof quality !== 'object') return null;

    var keys = Object.keys(quality);
    if (keys.length < 2) return null;

    var items = [];

    for (var i = 0; i < keys.length; i++) {
      var title = keys[i];
      var value = quality[title];
      var url = typeof value === 'string'
        ? value
        : (value && typeof value === 'object' ? value.url : '');

      if (!isJavdbUrl(url)) return null;
      items.push({ title: title, url: url });
    }

    return items.length >= 2 ? items : null;
  }

  function showPick(items, callbacks) {
    if (typeof Lampa === 'undefined' || !Lampa.Select || typeof Lampa.Select.show !== 'function')
      return false;

    try {
      if (Lampa.Loading && typeof Lampa.Loading.stop === 'function')
        Lampa.Loading.stop();
    } catch (e) {}

    try {
      Lampa.Select.show({
        title: 'Chọn nguồn',
        items: items,
        onSelect: function(item) {
          try { callbacks.select(item); } catch (e) { log('select error', e && e.message); }
        },
        onBack: function() {
          try { callbacks.back(); } catch (e) { log('back error', e && e.message); }
        }
      });
      return true;
    } catch (e) {
      log('Select.show error', e && e.message);
      return false;
    }
  }

  // Phát với nguồn đã chọn: bỏ quality để Lampa không tự đổi link theo
  // video_quality_default (getUrlQuality sẽ ghi đè lựa chọn của người dùng).
  function applyChoice(data, url) {
    try {
      data.url = url;
      delete data.quality;
    } catch (e) {}
  }

  function hookPlayer() {
    if (typeof Lampa === 'undefined' || !Lampa.Player || typeof Lampa.Player.play !== 'function')
      return false;
    if (Lampa.Player.play.__javdbWrapped) return true;

    var orig = Lampa.Player.play;

    Lampa.Player.play = function(data) {
      try {
        if (data && !data.__javdbPicked) {
          var items = qualityItems(data);
          if (items) {
            var self = this;
            var args = arguments;
            var playDefault = function() {
              data.__javdbPicked = true;
              applyChoice(data, items[0].url);
              orig.apply(self, args);
            };
            var shown = showPick(items, {
              select: function(item) {
                data.__javdbPicked = true;
                applyChoice(data, item.url);
                orig.apply(self, args);
              },
              back: playDefault
            });
            if (shown) {
              log('popup', items.length, 'nguồn:', data.title || data.url);
              return;
            }
          }
        }
      } catch (e) {
        log('play hook error', e && e.message);
      }
      return orig.apply(this, arguments);
    };

    Lampa.Player.play.__javdbWrapped = true;
    log('plugin ready (Player.play hooked)');
    return true;
  }

  // "Tiếp theo" trong player: playlist item có url là hàm -> chọn nguồn rồi mới trả url.
  function hookPlaylist() {
    if (typeof Lampa === 'undefined' || !Lampa.Player || typeof Lampa.Player.playlist !== 'function')
      return false;
    if (Lampa.Player.playlist.__javdbWrapped) return true;

    var orig = Lampa.Player.playlist;

    Lampa.Player.playlist = function(list) {
      try {
        if (list && typeof list.length === 'number') {
          for (var i = 0; i < list.length; i++) {
            var item = list[i];
            if (!item || typeof item.url !== 'function' || item.url.__javdbWrapped) continue;

            (function(entry) {
              var resolve = entry.url;
              entry.url = function(done) {
                var self = this;
                resolve.call(self, function() {
                  try {
                    if (!entry.__javdbPicked) {
                      var items = qualityItems(entry);
                      if (items) {
                        entry.__javdbPicked = true;
                        var fallback = function() {
                          applyChoice(entry, items[0].url);
                          done();
                        };
                        var shown = showPick(items, {
                          select: function(chosen) {
                            applyChoice(entry, chosen.url);
                            done();
                          },
                          back: fallback
                        });
                        if (shown) return;
                      }
                    }
                  } catch (e) {
                    log('playlist pick error', e && e.message);
                  }
                  done();
                });
              };
              entry.url.__javdbWrapped = true;
            })(item);
          }
        }
      } catch (e) {
        log('playlist hook error', e && e.message);
      }
      return orig.apply(this, arguments);
    };

    Lampa.Player.playlist.__javdbWrapped = true;
    return true;
  }

  function start() {
    var ok = hookPlayer();
    if (ok) hookPlaylist();
    if (ok && hookPlaylist()) return;
    setTimeout(start, 300);
  }

  start();
})();
