/*
 * Sync Settings — đồng bộ CÀI ĐẶT Lampa (UI/Player) giữa các trình duyệt /
 * thiết bị cùng một Lampac backend.
 *
 * Cơ chế: Lampac Sync module (sync.js / sync_v2) sync theo danh sách key
 * `window.lampac_storage_import_keys` (mảng tên key Storage). Plugin này
 * khai báo danh sách key CÀI ĐẶT (không phải dữ liệu cá nhân) để sync_v2
 * tự export/import 2 chiều. Tiến độ xem (timecode) đã có module riêng.
 *
 * Không sync: tài khoản, token, uid, thiết bị, danh sách plugin, bookmark,
 * lịch sử (online_view/online_watched_last - module riêng), cache.
 *
 * Cần nạp TRƯỚC sync.js (ApiController thêm đúng thứ tự).
 */
(function () {
  'use strict';

  if (window.lampac_sync_settings_plugin) return;
  window.lampac_sync_settings_plugin = true;

  // Key cài đặt Lampa (SettingsApi fields) — lấy từ app.min.js (Storage.field).
  var SETTINGS_KEYS = [
    'adult_content_view', 'advanced_animation', 'animation', 'background',
    'background_type', 'black_style', 'card_episodes', 'card_interfice_cover',
    'card_interfice_poster', 'card_interfice_reactions', 'card_quality',
    'glass_opacity', 'glass_style', 'interface_size', 'interface_sound_level',
    'interface_sound_play', 'keyboard_type', 'language', 'lgbt_content_block',
    'light_version', 'mask', 'menu_always', 'navigation_type', 'parse_in_search',
    'parse_lang', 'parse_timeout', 'parser_torrent_type', 'parser_use',
    'parser_use_link', 'player', 'player_external_fullscreen', 'player_hls_method',
    'player_launch_trailers', 'player_normalization', 'player_rewind',
    'player_scale_method', 'player_timecode', 'playlist_next', 'poster_size',
    'protocol', 'proxy_tmdb', 'proxy_tmdb_auto', 'request_caching',
    'screensaver', 'screensaver_time', 'screensaver_type', 'source',
    'subtitles_backdrop', 'subtitles_size', 'subtitles_start', 'subtitles_stroke',
    'tmdb_lang', 'tmdb_proxy', 'tmdb_proxy_image', 'torrserver_preload',
    'torrserver_tracktimecode', 'torrserver_use_link', 'video_quality_default'
  ];

  var FULL_KEYS = [
    'subtitles_size', 'subtitles_stroke', 'subtitles_backdrop', 'subtitles_start',
    'player_normalization_power', 'player_normalization_type', 'player_normalization_smooth',
    'player_segments_skip', 'player_segments_ad', 'player_subs_shift_time',
    'player_volume', 'player_speed', 'player_size', 'player_segments_',
    'menu_sort', 'menu_hide', 'pages_save_total', 'full_btn_priority',
    'region', 'timetable', 'recomends_list'
  ];

  function registerKeys() {
    if (!window.lampac_storage_import_keys)
      window.lampac_storage_import_keys = [];

    var all = SETTINGS_KEYS.concat(FULL_KEYS);
    for (var i = 0; i < all.length; i++) {
      var k = all[i];
      if (window.lampac_storage_import_keys.indexOf(k) === -1)
        window.lampac_storage_import_keys.push(k);
    }
  }

  registerKeys();

  // sync.js nạp sau có thể gọi import_keys lúc init — registerKeys đã chạy
  // đồng bộ (file này chạy trước sync.js theo thứ tự plugin list).
  try {
    console.log('[SyncSettings] ' + window.lampac_storage_import_keys.length + ' keys');
  } catch (e) { }
})();
