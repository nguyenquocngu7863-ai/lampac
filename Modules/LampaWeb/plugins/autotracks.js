/*
 * Auto Tracks — tự chọn audio + phụ đề theo ngôn ngữ ưa thích
 * -----------------------------------------------------------
 * Khi player nạp xong danh sách track, plugin tự động:
 *  - chọn audio đúng ngôn ngữ cài đặt (mặc định: Tiếng Anh)
 *  - bật phụ đề đúng ngôn ngữ cài đặt (mặc định: Tiếng Việt)
 *
 * Hoạt động với audio track của HLS/DASH/native video và phụ đề nhúng
 * lẫn phụ đề ngoài (StremioSub/SubSense gắn qua Player.subtitles cũng
 * bắn sự kiện 'subs' nên được chọn tự động luôn).
 *
 * Cài đặt -> Trình phát:
 *  - "Tự chọn audio":  Tắt / Anh / Việt / Nhật / Hàn / Trung / Nga
 *  - "Tự bật phụ đề":  Tắt / Việt / Anh
 *
 * Nếu track đang chọn sẵn đã đúng ngôn ngữ thì không đụng vào.
 */
(function () {
  'use strict';

  if (window.lampac_autotracks) return;
  window.lampac_autotracks = true;

  var SET_AUDIO = 'autotracks_audio';
  var SET_SUB = 'autotracks_sub';

  var LANGS = {
    en: ['en', 'eng', 'english', 'tieng anh', 'tiếng anh'],
    vi: ['vi', 'vie', 'viet', 'vietnamese', 'tieng viet', 'tiếng việt', 'việt'],
    ja: ['ja', 'jpn', 'japanese', 'nhat', 'nhật'],
    ko: ['ko', 'kor', 'korean', 'han', 'hàn'],
    zh: ['zh', 'chi', 'zho', 'chinese', 'mandarin', 'trung'],
    ru: ['ru', 'rus', 'russian', 'nga']
  };

  function log() {
    var args = ['[AutoTracks]'].concat(Array.prototype.slice.call(arguments));
    console.log.apply(console, args);
  }

  function storageGet(name, def) {
    var v = Lampa.Storage.get(name, def);
    return v === undefined || v === null || v === '' ? def : v + '';
  }

  function textOf(track) {
    var parts = [];
    if (track.language) parts.push(track.language);
    if (track.lang) parts.push(track.lang); // hls.js audioTracks dùng .lang
    if (track.name) parts.push(track.name);
    if (track.label) parts.push(track.label);
    if (track.title) parts.push(track.title);
    return parts.join(' ').toLowerCase();
  }

  function matchLang(track, code) {
    var hay = textOf(track);
    if (!hay) return false;

    var words = hay.split(/[^a-z\u00C0-\u024F\u1E00-\u1EFF]+/);
    var list = LANGS[code] || [code];

    for (var i = 0; i < list.length; i++) {
      var needle = list[i];
      // Mã ngắn (vi, en, vie...) so theo NGUYÊN TỪ để 'en' không dính
      // trong 'french'; cụm dài so theo chuỗi con.
      if (needle.length <= 3 && needle.indexOf(' ') === -1) {
        if (words.indexOf(needle) >= 0) return true;
      } else if (hay.indexOf(needle) >= 0) {
        return true;
      }
    }
    return false;
  }

  /* ── Audio ── */
  function selectAudio(tracks, code) {
    if (!tracks || tracks.length < 2) return;

    var i;

    // Track đang bật đã đúng ngôn ngữ -> giữ nguyên
    for (i = 0; i < tracks.length; i++) {
      if ((tracks[i].enabled || tracks[i].selected) && matchLang(tracks[i], code)) return;
    }

    var target = null;
    for (i = 0; i < tracks.length; i++) {
      if (matchLang(tracks[i], code)) { target = tracks[i]; break; }
    }
    if (!target) {
      log('khong co audio', code, 'trong', tracks.length, 'track');
      return;
    }

    try {
      for (i = 0; i < tracks.length; i++) {
        tracks[i].enabled = false;
        tracks[i].selected = false;
      }
      target.enabled = true;
      target.selected = true;
      if (typeof target.onSelect === 'function') target.onSelect(target);
      log('da chon audio:', textOf(target) || code);
    } catch (error) {
      log('loi chon audio:', error.message || error);
    }
  }

  /* ── Chọn phụ đề khớp file nhất ──
   * Player.play(params) -> params.title là tên file đang phát (vd
   * "Mechanic.Resurrection.2016.2160p.HEVC.DV.HDR.Atmos-FraMeSToR.mkv").
   * Các bản sub có label/fileName/releaseName (AIOStreams API trả fileName
   * + releaseName; SubDL/SubSource trả release_name).
   * Chấm điểm theo token trùng: năm, độ phân giải, source (bluray/web-dl),
   * codec (x264/x265/hevc), group (sau dấu '-' cuối), episode (S01E02). */
  var currentFileHint = '';

  function tokenize(text) {
    return (text || '').toString().toLowerCase()
      .replace(/[\[\]\(\)\{\},;]/g, ' ')
      .replace(/\.(mkv|mp4|avi|mov|webm|srt|ass|vtt|ssa|sub)\b/g, ' ')
      .split(/[^a-z0-9]+/)
      .filter(function (t) { return t && t.length > 1; });
  }

  function normRes(t) {
    if (t === '2160' || t === '4k' || t === 'uhd') return '2160p';
    if (t === '1440') return '1440p';
    if (t === '1080') return '1080p';
    if (t === '720') return '720p';
    if (t === '480') return '480p';
    return t;
  }

  var STOP = {
    the: 1, a: 1, an: 1, and: 1, of: 1, to: 1, in: 1, on: 1, for: 1, with: 1,
    mkv: 1, mp4: 1, srt: 1, vtt: 1, ass: 1, sub: 1, subtitle: 1, subtitles: 1
  };

  function scoreTrack(track, hint) {
    if (!hint) return 0;
    var ht = tokenize(hint);
    if (!ht.length) return 0;
    var hset = Object.create(null), hres = false, hyear = false, hep = '';
    ht.forEach(function (t) {
      if (STOP[t]) return;
      t = normRes(t);
      if (/^(19|20)\d{2}$/.test(t)) { hyear = true; }
      if (/^s\d{1,2}$/.test(t) || /^e\d{1,2}$/.test(t)) hep += t + ' ';
      if (/^\d{3,4}p$/.test(t)) hres = true;
      hset[t] = 1;
    });

    var tt = tokenize([
      track.label, track.fileName, track.releaseName, track.name, track.title
    ].filter(Boolean).join(' '));
    if (!tt.length) return 0;

    var score = 0, seen = Object.create(null);
    tt.forEach(function (t) {
      if (STOP[t]) return;
      t = normRes(t);
      if (seen[t]) return;
      seen[t] = 1;
      if (t === '2160p' && hset[t]) score += 6;
      else if (/^\d{3,4}p$/.test(t)) { if (hset[t]) score += 5; }
      else if (/^(19|20)\d{2}$/.test(t)) { if (hset[t]) score += 4; }
      else if (/^s\d{1,2}$/.test(t) || /^e\d{1,2}$/.test(t)) { if (hep.indexOf(t + ' ') >= 0) score += 4; }
      else if (hset[t]) score += 2;
    });

    // release group: token cuối của hint nằm sau '-' -> cộng thêm
    var m = /-([A-Za-z0-9]+)$/.exec((hint || '').replace(/\.(mkv|mp4|avi|m3u8)$/i, ''));
    if (m) {
      var g = m[1].toLowerCase();
      if (tt.indexOf(g) >= 0) score += 5;
    }
    return score;
  }

  function saveHintFromParams(params) {
    try {
      var hint = '';
      if (params) {
        hint = params.title || params.file || '';
        if (!hint && params.movie) hint = params.movie.title || params.movie.name || '';
      }
      if (!hint && Lampa.Player && typeof Lampa.Player.playlist === 'function') {
        var pl = Lampa.Player.playlist();
        if (pl && pl[0] && pl[0].title) hint = pl[0].title;
      }
      if (hint) currentFileHint = hint;
    } catch (e) { }
  }

  /* ── Subtitles ── */
  function selectSub(subs, code) {
    if (!subs || !subs.length) return;
    var matchOn = storageGet('autotracks_sub_match', 'true') !== 'false';

    var i;

    // Sub đang bật đã đúng ngôn ngữ → giữ nguyên, NHƯNG nếu bật chế độ
    // "chọn sub khớp file nhất" và có bản khác cùng ngôn ngữ khớp file hơn
    // (Lampa/stremiosub tự chọn sẵn bản đầu, vd 1080p 3D) thì chuyển sang
    // bản khớp nhất.
    var current = null;
    for (i = 0; i < subs.length; i++) {
      if (subs[i].selected && subs[i].index !== -1 && matchLang(subs[i], code)) { current = subs[i]; break; }
    }

    var target = null;
    var bestScore = -1;
    for (i = 0; i < subs.length; i++) {
      if (subs[i].index === -1) continue; // mục "Tắt"
      if (!matchLang(subs[i], code)) continue;
      var sc = matchOn ? scoreTrack(subs[i], currentFileHint) : 0;
      if (sc > bestScore || target === null) { target = subs[i]; bestScore = sc; }
    }

    if (current && (target === null || !matchOn || bestScore <= 0 ||
        scoreTrack(current, currentFileHint) >= bestScore))
      return;

    if (target && bestScore > 0) log('chon sub khop file nhat:', textOf(target), 'score=' + bestScore);
    if (!target) {
      log('khong co sub', code, 'trong', subs.length, 'ban');
      return;
    }

    try {
      for (i = 0; i < subs.length; i++) {
        subs[i].mode = 'disabled';
        subs[i].selected = false;
      }
      target.mode = 'showing';
      target.selected = true;
      if (typeof target.onSelect === 'function') target.onSelect(target);

      if (Lampa.PlayerVideo && typeof Lampa.PlayerVideo.subsview === 'function')
        Lampa.PlayerVideo.subsview(true);

      log('da bat sub:', textOf(target) || code);
    } catch (error) {
      log('loi bat sub:', error.message || error);
    }
  }

  /* ── Settings ── */
  function installSettings() {
    if (!Lampa.SettingsApi) return;

    Lampa.SettingsApi.addParam({
      component: 'player',
      param: {
        name: SET_AUDIO,
        type: 'select',
        values: {
          off: 'Tắt',
          en: 'Tiếng Anh',
          vi: 'Tiếng Việt',
          ja: 'Tiếng Nhật',
          ko: 'Tiếng Hàn',
          zh: 'Tiếng Trung',
          ru: 'Tiếng Nga'
        },
        default: 'en'
      },
      field: {
        name: 'Tự chọn audio',
        description: 'Tự chuyển sang track audio đúng ngôn ngữ khi phim có nhiều track.'
      }
    });

    Lampa.SettingsApi.addParam({
      component: 'player',
      param: {
        name: 'autotracks_sub_match',
        type: 'trigger',
        values: '',
        default: true
      },
      field: {
        name: 'Chọn sub khớp file nhất',
        description: 'Khi có nhiều phụ đề cùng ngôn ngữ, tự chọn bản trùng nhiều token nhất với tên file đang phát (năm, 1080p, HEVC, nhóm).'
      }
    });

    Lampa.SettingsApi.addParam({
      component: 'player',
      param: {
        name: SET_SUB,
        type: 'select',
        values: {
          off: 'Tắt',
          vi: 'Tiếng Việt',
          en: 'Tiếng Anh'
        },
        default: 'vi'
      },
      field: {
        name: 'Tự bật phụ đề',
        description: 'Tự bật phụ đề đúng ngôn ngữ (kể cả phụ đề tự tải từ SubDL/SubSource).'
      }
    });
  }

  /* ── Hook player events ── */
  function hookPlay() {
    if (!Lampa.Player || typeof Lampa.Player.play !== 'function' || Lampa.Player.play.__atHintWrapped) return;
    var orig = Lampa.Player.play;
    Lampa.Player.play = function (params) {
      saveHintFromParams(params);
      return orig.apply(this, arguments);
    };
    Lampa.Player.play.__atHintWrapped = true;
  }

  function start() {
    if (start.done) return;
    start.done = true;

    installSettings();
    hookPlay();

    if (!Lampa.PlayerVideo || !Lampa.PlayerVideo.listener || typeof Lampa.PlayerVideo.listener.follow !== 'function') {
      log('PlayerVideo.listener khong kha dung — bo qua');
      return;
    }

    Lampa.PlayerVideo.listener.follow('tracks', function (e) {
      var code = storageGet(SET_AUDIO, 'en');
      if (code === 'off') return;
      // setTimeout: để Lampa xử lý xong track mặc định rồi mới đổi
      setTimeout(function () { selectAudio(e && e.tracks, code); }, 0);
    });

    Lampa.PlayerVideo.listener.follow('subs', function (e) {
      var code = storageGet(SET_SUB, 'vi');
      if (code === 'off') return;
      setTimeout(function () { selectSub(e && e.subs, code); }, 0);
    });

    log('plugin ready');
  }

  function waitForLampa() {
    if (typeof Lampa === 'undefined' || !Lampa.Player || !Lampa.Listener) {
      setTimeout(waitForLampa, 300);
      return;
    }

    if (window.appready) {
      start();
      return;
    }

    Lampa.Listener.follow('app', function (e) {
      if (e.type === 'ready') start();
    });
    setTimeout(function check() {
      if (!window.appready) {
        setTimeout(check, 500);
        return;
      }
      start();
    }, 500);
  }

  waitForLampa();
})();
