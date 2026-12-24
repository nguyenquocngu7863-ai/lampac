(function () {
  'use strict';

  // Lampa plugin: "KKPhim" — thuần JS, không cần module/controller Lampac.
  // Nguồn dữ liệu: API công khai https://phimapi.com (JSON), ảnh https://phimimg.com
  //   - Trang chủ / danh sách / thể loại: /v1/api/home, /v1/api/danh-sach/{type}, /v1/api/the-loai/{slug}
  //   - Chi tiết + tập: /phim/{slug} → link_m3u8 (HLS), CDN trả Access-Control-Allow-Origin: *
  //   - Tìm kiếm: /v1/api/tim-kiem?keyword=
  // Đăng ký vào Lampa.Search ("KKPhim") và sidebar menu.

  if (window.plugin_kkphim_ready) return;
  window.plugin_kkphim_ready = true;

  var API = 'https://phimapi.com';
  var IMG = 'https://phimimg.com/';
  var SOURCE = 'kkphim';
  var TITLE = 'KKPhim';
  var CACHE_MS = 60000;

  var ICON = '<svg width="200" height="200" viewBox="0 0 200 200" fill="none" xmlns="http://www.w3.org/2000/svg">' +
    '<rect x="22" y="38" width="156" height="124" rx="18" stroke="currentColor" stroke-width="12"/>' +
    '<path d="M84 74l42 26-42 26V74z" fill="currentColor"/></svg>';

  // Loại phim (type_slug của phimapi)
  var TYPES = [
    { slug: 'phim-le', name: 'Phim lẻ' },
    { slug: 'phim-bo', name: 'Phim bộ' },
    { slug: 'hoat-hinh', name: 'Hoạt hình' },
    { slug: 'tv-shows', name: 'TV Shows' }
  ];

  // Thể loại (dùng /v1/api/the-loai/{slug}); lấy động từ /v1/api/the-loai, fallback danh sách tĩnh
  var GENRES_STATIC = [
    { slug: 'hanh-dong', name: 'Hành Động' },
    { slug: 'tinh-cam', name: 'Tình Cảm' },
    { slug: 'hoat-hinh', name: 'Hoạt Hình' },
    { slug: 'kinh-di', name: 'Kinh Dị' },
    { slug: 'co-trang', name: 'Cổ Trang' },
    { slug: 'vien-tuong', name: 'Viễn Tưởng' },
    { slug: 'hinh-su', name: 'Hình Sự' },
    { slug: 'phi-luu', name: 'Phiêu Lưu' },
    { slug: 'tai-lieu', name: 'Tài Liệu' },
    { slug: 'tam-ly', name: 'Tâm Lý' },
    { slug: 'bi-an', name: 'Bí Ẩn' },
    { slug: 'gay-can', name: 'Gây Cấn' },
    { slug: 'gia-dinh', name: 'Gia Đình' },
    { slug: 'chinh-kich', name: 'Chính Kịch' },
    { slug: 'hoc-duong', name: 'Học Đường' },
    { slug: 'hai-huoc', name: 'Hài Hước' },
    { slug: 'vo-thuat', name: 'Võ Thuật' },
    { slug: 'chien-tranh', name: 'Chiến Tranh' },
    { slug: 'the-thao', name: 'Thể Thao' }
  ];

  // ── CSS: poster dọc 2:3 chuẩn kiểu Lampa ──
  function installStyle() {
    if (document.getElementById('kkphim-style')) return;
    var st = document.createElement('style');
    st.id = 'kkphim-style';
    st.textContent = [
      // card poster dọc 2:3, bo góc, tiêu đề 2 dòng (chỉ khi đang ở activity KKPhim)
      'body.kkphim-active .card .card__view { padding-bottom: 150% !important; width: 100% !important; }',
      'body.kkphim-active .card .card__img { border-radius: 1em !important; width: 100% !important; height: 100% !important; object-fit: cover !important; }',
      'body.kkphim-active .card .card__title { font-size: 1.3em !important; line-height: 1.2 !important; max-height: 3.2em !important; -webkit-line-clamp: 2; line-clamp: 2; }',
      'body.kkphim-active .card .card__age { margin-top: .35em !important; font-size: .9em !important; opacity: .6; }',
      // row ngang: card rộng chuẩn Lampa
      'body.kkphim-active .items-line .card { width: 12.75em !important; padding-bottom: 0 !important; }',
      // trang danh sách (grid 5 cột): card theo cột, padding của category-full
      'body.kkphim-active .category-full .card { width: 100% !important; padding: 0 0.5em 1em 0.5em !important; }'
    ].join('\n');
    document.head.appendChild(st);
  }

  function mark(on) {
    if (!document.body) return;
    document.body.classList.toggle('kkphim-active', !!on);
  }

  var mem = {};
  function mget(k) {
    var c = mem[k];
    return c && Date.now() - c.t < CACHE_MS ? c.v : null;
  }
  function mset(k, v) { mem[k] = { t: Date.now(), v: v }; }

  function net() {
    var n = new Lampa.Reguest();
    n.timeout(15000);
    return n;
  }

  function img(u) {
    if (!u) return '';
    if (/^https?:\/\//i.test(u)) return u;
    return IMG + String(u).replace(/^\/+/, '');
  }

  function toCard(it) {
    var poster = img(it.poster_url);
    var thumb = img(it.thumb_url);
    return {
      source: SOURCE,
      title: it.name || it.origin_name || 'Không tên',
      original_title: it.origin_name || '',
      release_date: it.year ? String(it.year) : '0000',
      year: it.year || 0,
      slug: it.slug,
      img: poster || thumb,
      poster: poster || thumb,
      background_image: thumb || poster,
      quality: it.quality || '',
      language: it.lang || '',
      episode_current: it.episode_current || '',
      category: (it.category || []).map(function (c) { return c.name; }).join(', '),
      country: (it.country || []).map(function (c) { return c.name; }).join(', '),
      time: it.time || ''
    };
  }

  // Chuẩn hoá response phimapi → {results, total_pages, page, total_items}
  function parseList(json) {
    if (!json || json.status === false) return null;
    var data = json.data || json;
    var items = data.items || json.items || [];
    if (!Array.isArray(items)) items = [];
    var pg = (data.params && data.params.pagination) || json.pagination || {};
    return {
      results: items.map(toCard),
      total_pages: pg.totalPages || 1,
      page: pg.currentPage || 1,
      total_items: pg.totalItems || 0
    };
  }

  function loadList(url, cb) {
    var cached = mget(url);
    if (cached) return cb(cached);
    net().silent(url, function (json) {
      var out = parseList(json);
      if (!out) return cb(null);
      mset(url, out);
      cb(out);
    }, function () { cb(null); });
  }

  // ── Phát phim: lấy detail → chọn tập/nguồn → HLS ──
  function loadDetail(slug, cb) {
    var key = 'detail:' + slug;
    var cached = mget(key);
    if (cached) return cb(cached);
    net().silent(API + '/phim/' + encodeURIComponent(slug), function (json) {
      if (!json || !json.movie) return cb(null);
      mset(key, json);
      cb(json);
    }, function () { cb(null); });
  }

  function startPlay(movie, server, ep) {
    var url = ep && ep.link_m3u8;
    if (!url) {
      Lampa.Noty.show('Nguồn này không có link m3u8');
      return;
    }
    var controller = Lampa.Controller.enabled().name;
    var title = (movie.name || 'KKPhim') + (ep.name && ep.name !== 'Full' ? ' · ' + ep.name : '');
    var video = {
      title: title,
      url: url,
      source: SOURCE,
      hls_type: 'hlsjs'
    };
    Lampa.Player.play(video);
    Lampa.Player.playlist([video]);
    Lampa.Player.callback(function () {
      Lampa.Controller.toggle(controller);
    });
  }

  // Chọn server (nếu nhiều) rồi chọn tập
  function pickStream(json) {
    var movie = json.movie || {};
    var servers = json.episodes || [];
    if (!servers.length) {
      Lampa.Noty.show('Phim chưa có tập nào');
      return;
    }

    function pickEpisode(server) {
      var eps = server.server_data || [];
      if (!eps.length) {
        Lampa.Noty.show('Server này không có tập');
        return;
      }
      if (eps.length === 1) {
        startPlay(movie, server, eps[0]);
        return;
      }
      var items = eps.map(function (ep, idx) {
        return { title: ep.name || ('Tập ' + (idx + 1)), ep: ep };
      });
      Lampa.Select.show({
        title: movie.name || 'Chọn tập',
        items: items,
        onBack: function () { Lampa.Controller.toggle('content'); },
        onSelect: function (a) {
          startPlay(movie, server, a.ep);
        }
      });
    }

    if (servers.length === 1) {
      pickEpisode(servers[0]);
      return;
    }

    var items = servers.map(function (s) {
      return { title: s.server_name || 'Server', server: s };
    });
    Lampa.Select.show({
      title: movie.name || 'Chọn nguồn',
      items: items,
      onBack: function () { Lampa.Controller.toggle('content'); },
      onSelect: function (a) {
        pickEpisode(a.server);
      }
    });
  }

  function playSlug(slug, title) {
    Lampa.Loading.start(function () { Lampa.Loading.stop(); });
    loadDetail(slug, function (json) {
      Lampa.Loading.stop();
      if (!json) {
        Lampa.Noty.show('Không tải được phim: ' + (title || slug));
        return;
      }
      pickStream(json);
    });
  }

  // ── Card emit: chọn card trong lưới → phát ──
  function cardEmit(el) {
    return {
      onlyEnter: function () { playSlug(el.slug, el.title); },
      onFocus: function () { },
      onLong: function () { }
    };
  }

  function prepareResults(results) {
    results.forEach(function (el) {
      el.source = SOURCE;
      el.params = { emit: cardEmit(el) };
    });
    return results;
  }

  function makeLine(row) {
    row.total_pages = row.total_pages || 1;
    row.params = { items: { mapping: 'line', view: 7, align_left: false }, scroll: { horizontal: true, step: 300 } };
    prepareResults(row.results);
    return Lampa.Utils.addSource(row, SOURCE);
  }

  // ── Component: trang chủ KKPhim (rows) ──
  var HOME_ROWS = [
    { title: 'Mới cập nhật', url: API + '/v1/api/home' },
    { title: 'Phim lẻ', url: API + '/v1/api/danh-sach/phim-le?page=1', filter: 'type' },
    { title: 'Phim bộ', url: API + '/v1/api/danh-sach/phim-bo?page=1', filter: 'type' },
    { title: 'Hoạt hình', url: API + '/v1/api/danh-sach/hoat-hinh?page=1', filter: 'type' },
    { title: 'TV Shows', url: API + '/v1/api/danh-sach/tv-shows?page=1', filter: 'type' }
  ];

  function Feed(object) {
    var comp = Lampa.Maker.make('Main', object);

    comp.use({
      onCreate: function () {
        var self = comp;
        var i = 0;
        var rows = [];

        function next() {
          if (i >= HOME_ROWS.length) {
            if (!rows.length) {
              Lampa.Noty.show('Không tải được KKPhim');
              self.activity.loader(false);
              return;
            }
            self.build(rows.map(makeLine));
            return;
          }
          var def = HOME_ROWS[i++];
          loadList(def.url, function (out) {
            if (out && out.results.length) {
              rows.push({ title: def.title, url: def.url, results: out.results, total_pages: out.total_pages });
            }
            next();
          });
        }
        next();
      },
      onInstance: function (line, data) {
        line.use({
          onMore: function () {
            var listUrl = data.url;
            Lampa.Activity.push({ url: listUrl, title: data.title, component: 'kkphim_list', page: 1 });
          }
        });
      }
    });

    return comp;
  }

  // ── Component: danh sách (phân trang + đổi loại/thể loại) ──
  function List(object) {
    // Category đọc params.items từ object.params (object.params = params của activity) → grid 5 cột poster
    object.params = object.params || {};
    object.params.items = object.params.items || { mapping: 'grid', cols: 5 };
    var comp = Lampa.Maker.make('Category', object, function (module) {
      module.toggle(Lampa.Maker.module('Category').MASK.base, 'Pagination');
    });
    var self = comp;
    var base = object.url || (API + '/v1/api/danh-sach?');
    var kind = object.kind || 'list'; // 'list' | 'type' | 'genre'

    function buildUrl(page) {
      var p = base;
      if (p.indexOf('?') === -1) p += '?';
      else if (!/[?&]$/.test(p)) p += '&';
      return p + 'page=' + page;
    }

    function load(resolve, reject) {
      var page = object.page || 1;
      loadList(buildUrl(page), function (out) {
        if (!out || !out.results.length) {
          if (reject) reject();
          else { Lampa.Noty.show('Hết nội dung'); self.activity.loader(false); }
          return;
        }
        var data = {
          title: object.title,
          results: prepareResults(out.results),
          total_pages: out.total_pages,
          page: out.page,
          params: { items: { mapping: 'grid', cols: 5 } }
        };
        if (resolve) resolve(data);
        else self.build(data);
      });
    }

    comp.use({
      onCreate: function () { load(); },
      onNext: function (resolve, reject) { load(resolve, reject); }
    });

    return comp;
  }

  // ── Tìm kiếm (Lampa.Search source) ──
  function searchSource(title) {
    return {
      title: title,
      search: function (params, oncomplite) {
        var query = params.query || '';
        var url = API + '/v1/api/tim-kiem?keyword=' + encodeURIComponent(query) + '&limit=64';
        var fallback = API + '/danh-sach/phim-moi-cap-nhat?page=' + (params.page || 1);
        net().silent(url, function (json) {
          var out = parseList(json);
          if (!out || !out.results.length) return oncomplite([]);
          oncomplite([makeLine({
            title: title + ' — ' + query,
            results: out.results,
            total_pages: out.total_pages,
            url: url
          })]);
        }, function () {
          oncomplite([]);
        });
      },
      onCancel: function () { },
      params: { lazy: true, align_left: true },
      onMore: function (params, close) {
        close();
        if (!params || !params.query) return;
        var q = params.query;
        Lampa.Activity.push({
          url: searchUrl(q),
          title: title + ' — ' + q,
          component: 'kkphim_list',
          page: 1,
          search: q
        });
      },
      onSelect: function (params, close) {
        close();
        var el = params.element;
        if (el && el.slug) playSlug(el.slug, el.title);
      }
    };
  }

  // ── Nút tìm phim (input → kkphim_list với /v1/api/tim-kiem) ──
  function searchUrl(q) {
    return API + '/v1/api/tim-kiem?keyword=' + encodeURIComponent(q) + '&limit=64';
  }

  function openSearch(value) {
    value = (value || '').trim();
    if (!value) return;
    Lampa.Activity.push({
      url: searchUrl(value),
      title: TITLE + ' — ' + value,
      component: 'kkphim_list',
      page: 1,
      search: value
    });
  }

  function askSearch() {
    var controller = (Lampa.Controller && Lampa.Controller.enabled) ? Lampa.Controller.enabled().name : 'content';
    Lampa.Input.edit({
      title: 'Tìm phim trên ' + TITLE,
      value: '',
      free: true,
      nosave: true
    }, function (value) {
      if (value) openSearch(value);
      else if (Lampa.Controller) Lampa.Controller.toggle(controller);
    });
  }

  var SEARCH_ICON = '<svg width="200" height="200" viewBox="0 0 200 200" fill="none" xmlns="http://www.w3.org/2000/svg">' +
    '<circle cx="88" cy="88" r="54" stroke="currentColor" stroke-width="14"/>' +
    '<path d="M128 128l42 42" stroke="currentColor" stroke-width="16" stroke-linecap="round"/></svg>';

  function addSearchButton() {
    if (window.kkphim_search_btn) return;
    if (!Lampa.Head || typeof Lampa.Head.addIcon !== 'function') return;
    window.kkphim_search_btn = true;
    var btn = Lampa.Head.addIcon(SEARCH_ICON, function () { askSearch(); });
    if (btn && btn.hide) btn.hide();
    // chỉ hiện nút khi đang ở activity KKPhim
    try {
      Lampa.Listener.follow('activity', function (e) {
        if (!btn) return;
        if (e.type === 'start') {
          if (e.component === 'kkphim' || e.component === 'kkphim_list') btn.show();
          else btn.hide();
        }
      });
    } catch (e) { }
  }

  // ── Sidebar menu item ──
  function addMenu() {
    if ($('.menu__item[data-kkphim]').length) return;
    var item = $('<li class="menu__item selector" data-kkphim="1">' +
      '<div class="menu__ico">' + ICON + '</div>' +
      '<div class="menu__text">' + TITLE + '</div></li>');

    item.on('hover:enter', function () {
      Lampa.Activity.push({ url: 'kkphim', title: TITLE, component: 'kkphim', page: 1 });
    });

    $('.menu .menu__list').eq(0).append(item);
  }

  // ── Full-detail hook: thêm nút "KKPhim" vào trang phim của app ──
  // Hợp đồng plugin Lampa: Lampa.Manifest.plugins = { type:'video', onContextMenu, onContextLauch }
  function setupManifest() {
    if (!Lampa.Manifest) return;
    var manifest = {
      type: 'video',
      version: '1.0',
      name: TITLE,
      description: 'Xem phim KKPhim',
      onContextMenu: function () {
        return { name: 'Xem trên ' + TITLE, description: '' };
      },
      onContextLauch: function (object) {
        var q = (object && (object.title || object.name)) || '';
        var year = object && object.year ? object.year : (object && object.release_date ? parseInt(object.release_date, 10) : 0);
        var url = API + '/v1/api/tim-kiem?keyword=' + encodeURIComponent(q) + '&limit=64';
        if (year) url += '&year=' + year;
        Lampa.Activity.push({
          url: url,
          title: TITLE + ' — ' + q,
          component: 'kkphim_list',
          page: 1,
          search: q
        });
      }
    };
    if (!Lampa.Manifest.plugins) {
      try { Lampa.Manifest.plugins = manifest; } catch (e) { }
    } else if (Array.isArray(Lampa.Manifest.plugins)) {
      var dup = Lampa.Manifest.plugins.some(function (p) { return p && p.name === TITLE; });
      if (!dup) Lampa.Manifest.plugins.push(manifest);
    }
  }

  function start() {
    if (window.plugin_kkphim_started) return;
    if (!window.Lampa) return;
    if (!Lampa.Maker && !Lampa.Component) return;
    window.plugin_kkphim_started = true;

    installStyle();
    try {
      Lampa.Listener.follow('activity', function (e) {
        if (e.type === 'start' && e.component) {
          mark(e.component === 'kkphim' || e.component === 'kkphim_list');
        }
      });
    } catch (e) { }
    Lampa.Component.add('kkphim', Feed);
    Lampa.Component.add('kkphim_list', List);

    try {
      Lampa.Search.addSource(searchSource('KKPhim'));
    } catch (e) { }

    try { setupManifest(); } catch (e) { }

    addMenu();
    addSearchButton();
    Lampa.Listener.follow('app', function (e) {
      if (e.type === 'ready') { addMenu(); addSearchButton(); }
    });
  }

  // App tự nạp plugin lúc boot (window.appready) hoặc đã chạy sẵn khi nhập tay
  if (window.appready) start();
  else {
    if (window.Lampa && Lampa.Listener) Lampa.Listener.follow('app', function (e) { if (e.type === 'ready') start(); });
    // appready có thể vừa bật giữa chừng
    setTimeout(function () { if (!window.plugin_kkphim_started) { try { start(); } catch (e) { } } }, 3000);
  }
})();
