(function () {
  'use strict';

  // Lampa plugin: tab "Người lớn" ở sidebar.
  // 100% client-side: dữ liệu lấy từ API SISI có sẵn (/sisi + playlist_url của từng channel).
  // Không cần module Lampac riêng.

  if (window.plugin_adultfeed_ready) return;
  window.plugin_adultfeed_ready = true;

  var HOST = Lampa.Storage.get('adultfeed_host', 'http://localhost:9118');
  var SOURCE = 'adultfeed';
  var TITLE = 'Người lớn';
  // ── Layout kiểu "SISI restyle": poster 16:9, 2 cột (dọc) / 3 / 4 cột ──
  function installStyle() {
    if (document.getElementById('adultfeed-style')) return;
    var st = document.createElement('style');
    st.id = 'adultfeed-style';
    st.textContent = [
      'body.adultfeed-restyle .items-line .card.card--collection { padding-bottom: 1.1em !important; width: 25% !important; }',
      '@media screen and (max-width: 991px) { body.adultfeed-restyle .items-line .card.card--collection { width: 33.333% !important; } }',
      '@media screen and (orientation: portrait) and (max-width: 720px) { body.adultfeed-restyle .items-line .card.card--collection { width: 50% !important; } }',
      'body.adultfeed-restyle .card.card--collection .card__view { padding-bottom: 56.25% !important; margin-bottom: .7em !important; border-radius: 1.1em !important; }',
      'body.adultfeed-restyle .card.card--collection .card__img { border-radius: 1.1em !important; width: 100% !important; height: 100% !important; object-fit: cover !important; }',
      'body.adultfeed-restyle .card.card--collection.focus .card__view::after,',
      'body.adultfeed-restyle .card.card--collection.hover .card__view::after { top: -.35em !important; left: -.35em !important; right: -.35em !important; bottom: -.35em !important; border-width: .25em !important; border-radius: 1.45em !important; }',
      // trang "Xem thêm" dùng lưới 2/3/4 cột
      'body.adultfeed-restyle .category-full .card.card--collection { width: 25% !important; }',
      '@media screen and (max-width: 991px) { body.adultfeed-restyle .category-full .card.card--collection { width: 33.333% !important; } }',
      '@media screen and (orientation: portrait) and (max-width: 720px) { body.adultfeed-restyle .category-full .card.card--collection { width: 50% !important; } }'
    ].join('\n');
    document.head.appendChild(st);
  }

  function mark(on) {
    if (!document.body) return;
    document.body.classList.toggle('adultfeed-restyle', !!on);
  }

  var LIMIT = 4;      // request song song tối đa
  var PER_ROW = 8;    // item tối đa mỗi nguồn trong 1 row

  // Nhóm nguồn: alias = đoạn cuối playlist_url trong /sisi
  var GROUPS = [
    { key: 'viet', title: 'Việt mới', aliases: ['xnhau', 'vlxx', 'mbbg', 'qmhsex', 'sexvietdam', 'sexviettuyenchon', 'viet69z', 'viet69av', 'vnchich', 'heovl', 'xviet', 'topgai', 'thichsex', 'tangthon', 'suong3x'] },
    { key: 'tay', title: 'Tây mới', aliases: ['xds', 'xmr', 'epr', 'hqr', 'pornhat', 'txxx', 'hclips', 'upornia', 'vjav', 'anysex', 'fpv', 'ptx', 'sxyprn'] },
    { key: 'jav', title: 'JAV mới', aliases: ['javhdtoday', 'javguru', 'javmoi', 'javquick', 'javsub', 'av01', 'javbangers', 'javtiful', 'kawaijav'] },
    { key: 'cam', title: 'Cam live', aliases: ['bgs', 'runetki'] }
  ];

  var menu_cache = null;
  var rows_cache = null;
  var rows_time = 0;
  var CACHE_MS = 60000;

  function net() {
    var n = new Lampa.Reguest();
    n.timeout(12000);
    return n;
  }

  function shuffle(a) {
    for (var i = a.length - 1; i > 0; i--) {
      var j = Math.floor(Math.random() * (i + 1));
      var t = a[i]; a[i] = a[j]; a[j] = t;
    }
    return a;
  }

  function fixCards(list) {
    list.forEach(function (m) {
      m.background_image = m.picture;
      m.poster = m.picture;
      m.img = m.picture;
      if (!m.name) m.name = '';
    });
    return list;
  }

  function qualityDefault(q) {
    if (!q) return '';
    var keys = Lampa.Arrays.getKeys(q);
    return keys.length ? q[keys[0]] : '';
  }

  function play(el) {
    var controller = Lampa.Controller.enabled().name;
    Lampa.Loading.start(function () { Lampa.Loading.stop(); });

    if (el.json) {
      net().silent(el.video + '&json=true', function (data) {
        Lampa.Loading.stop();
        var q = data.qualitys || data;
        var url = qualityDefault(q);
        if (!url) { Lampa.Noty.show('Không lấy được luồng phát'); return; }

        var video = { title: el.name, url: url };
        if (/\.m3u8?(?:$|[?#])/i.test(url)) video.hls_type = 'hlsjs';
        Lampa.Player.play(video);
        Lampa.Player.playlist([video]);
        Lampa.Player.callback(function () { Lampa.Controller.toggle(controller); });
      }, function () {
        Lampa.Loading.stop();
        Lampa.Noty.show('Không lấy được luồng phát');
      });
    } else {
      Lampa.Loading.stop();
      var video = { title: el.name, url: el.video };
      if (/\.m3u8?(?:$|[?#])/i.test(el.video)) video.hls_type = 'hlsjs';
      Lampa.Player.play(video);
      Lampa.Player.playlist([video]);
      Lampa.Player.callback(function () { Lampa.Controller.toggle(controller); });
    }
  }

  function cardEmit(el) {
    return {
      onlyEnter: function (target, data) { play(data || el); },
      onFocus: function () { },
      onLong: function () { }
    };
  }

  // ── API SISI ──
  function aliasOf(url) {
    var m = /\/([^\/?#]+)\/?(?:\?|#|$)/.exec(url || '');
    return m ? m[1].toLowerCase() : '';
  }

  function loadMenu(call) {
    if (menu_cache) return call(menu_cache);
    net().silent(HOST + '/sisi', function (json) {
      menu_cache = (json.channels || []).map(function (c) {
        return { title: c.title, url: c.playlist_url, alias: aliasOf(c.playlist_url) };
      });
      call(menu_cache);
    }, function () { call([]); });
  }

  function pickChannels(menu, group, n) {
    var byAlias = {};
    menu.forEach(function (c) { if (c.alias) byAlias[c.alias] = c; });
    var out = [];
    group.aliases.forEach(function (a) { if (byAlias[a]) { out.push(byAlias[a]); delete byAlias[a]; } });
    return shuffle(out).slice(0, n);
  }

  function fetchChannel(ch, cb) {
    var sep = ch.url.indexOf('?') === -1 ? '?' : '&';
    net().silent(ch.url + sep + 'pg=1', function (json) {
      if (!json || !json.list) return cb([]);
      cb(shuffle(fixCards(json.list)).slice(0, PER_ROW));
    }, function () { cb([]); });
  }

  // Tải song song có giới hạn
  function fetchAll(items, worker, done) {
    var i = 0, running = 0, results = [];
    if (!items.length) return done(results);

    function next() {
      while (running < LIMIT && i < items.length) {
        (function (item, idx) {
          running++;
          worker(item, function (res) {
            results[idx] = res;
            running--;
            if (i >= items.length && running === 0) done(results);
            else next();
          });
        })(items[i], i);
        i++;
      }
      if (i >= items.length && running === 0) done(results);
    }
    next();
  }

  function buildGroupRows(menu, call) {
    if (rows_cache && Date.now() - rows_time < CACHE_MS)
      return call(rows_cache);

    var rows = [];
    var mix = [];
    var idx = 0;

    function step() {
      if (idx >= GROUPS.length) {
        if (mix.length) rows.unshift({ title: 'Tổng hợp', url: 'all', results: shuffle(mix).slice(0, 24) });
        rows_cache = rows;
        rows_time = Date.now();
        return call(rows);
      }

      var g = GROUPS[idx];
      var sources = pickChannels(menu, g, 3);

      fetchAll(sources, fetchChannel, function (lists) {
        var items = [];
        lists.forEach(function (l) { items = items.concat(l); });
        items = shuffle(items);

        if (items.length) {
          mix = mix.concat(items.slice(0, 5));
          rows.push({ title: g.title, url: g.key, results: items });
        }

        idx++;
        step();
      });
    }

    step();
  }

  function makeLine(row) {
    row.total_pages = row.total_pages || 5;
    row.params = { items: { mapping: 'grid', cols: 3, align_left: true } };
    row.results.forEach(function (el) {
      el.source = SOURCE;
      el.params = { style: { name: 'collection' }, emit: cardEmit(el) };
    });
    return Lampa.Utils.addSource(row, SOURCE);
  }

  // ── Feed: nhiều row + "Xem thêm" cuối row ──
  function Feed(object) {
    var comp = Lampa.Maker.make('Main', object);
    mark(true);

    comp.use({
      onCreate: function () {
        var self = comp;
        loadMenu(function (menu) {
          if (!menu.length) { Lampa.Noty.show('Không tải được SISI'); self.activity.loader(false); return; }

          buildGroupRows(menu, function (rows) {
            if (!rows.length) { Lampa.Noty.show('Không có nội dung'); self.activity.loader(false); return; }
            self.build(rows.map(makeLine));
          });
        });
      },
      onInstance: function (line, data) {
        line.use({
          onMore: function () {
            Lampa.Activity.push({ url: data.url, title: data.title, component: 'adultfeed_list', page: 1 });
          }
        });
      },
      onDestroy: function () { mark(false); }
    });

    return comp;
  }

  // ── "Xem thêm": list phẳng theo nhóm, phân trang client-side ──
  function groupByKey(key) {
    for (var i = 0; i < GROUPS.length; i++) if (GROUPS[i].key === key) return GROUPS[i];
    return null;
  }

  function List(object) {
    var comp = Lampa.Maker.make('Category', object, function (module) {
      module.toggle(Lampa.Maker.module('Category').MASK.base, 'Pagination');
    });
    mark(true);

    var self = comp;

    function load(resolve, reject) {
      loadMenu(function (menu) {
        var page = object.page || 1;
        var aliases = [];

        if (object.url === 'all') GROUPS.forEach(function (g) { aliases = aliases.concat(g.aliases); });
        else {
          var g = groupByKey(object.url);
          aliases = g ? g.aliases.slice() : [];
        }

        var sources = pickChannels(menu, { aliases: aliases }, 6);
        fetchAll(sources, function (ch, cb) {
          var sep = ch.url.indexOf('?') === -1 ? '?' : '&';
          net().silent(ch.url + sep + 'pg=' + page, function (json) {
            cb(json && json.list ? shuffle(fixCards(json.list)).slice(0, PER_ROW) : []);
          }, function () { cb([]); });
        }, function (lists) {
          var items = [];
          var seen = {};
          lists.forEach(function (l) {
            l.forEach(function (it) {
              if (it && it.video && !seen[it.video]) { seen[it.video] = 1; items.push(it); }
            });
          });
          items = shuffle(items).slice(0, 60);

          var data = {
            title: object.title,
            results: items,
            total_pages: 5,
            params: { items: { mapping: 'grid', cols: 3 } }
          };

          if (!items.length) {
            if (reject) reject(); else { Lampa.Noty.show('Hết nội dung'); comp.activity.loader(false); }
            return;
          }

          items.forEach(function (el) {
            el.source = SOURCE;
            el.params = { style: { name: 'collection' }, emit: cardEmit(el) };
          });

          if (resolve) resolve(data); else self.build(data);
        });
      });
    }

    comp.use({
      onCreate: function () { load(); },
      onNext: function (resolve, reject) { load(resolve, reject); },
      onDestroy: function () { mark(false); }
    });

    return comp;
  }

  var ICON = [
    '<svg width="200" height="200" viewBox="0 0 200 200" fill="none" xmlns="http://www.w3.org/2000/svg">',
    '<path d="M100 168s-62-37-62-84a34 34 0 0 1 62-20 34 34 0 0 1 62 20c0 47-62 84-62 84z" stroke="currentColor" stroke-width="13"/>',
    '</svg>'
  ].join('');

  function addMenu() {
    if ($('.menu__item[data-adultfeed]').length) return;

    var item = $('<li class="menu__item selector" data-adultfeed="1">' +
      '<div class="menu__ico">' + ICON + '</div>' +
      '<div class="menu__text">' + TITLE + '</div></li>');

    item.on('hover:enter', function () {
      Lampa.Activity.push({ url: 'all', title: TITLE, component: 'adultfeed', page: 1 });
    });

    $('.menu .menu__list').eq(0).append(item);
  }

  function start() {
    if (!window.Lampa || !Lampa.Maker || !Lampa.Component) return;
    installStyle();
    Lampa.Component.add('adultfeed', Feed);
    Lampa.Component.add('adultfeed_list', List);
    addMenu();
  }

  if (window.appready) start();
  else Lampa.Listener.follow('app', function (e) { if (e.type === 'ready') start(); });
})();
