#!/usr/bin/env node
/**
 * netspy.js — mở 1 URL bằng Chrome THẬT (headful trên Xvnc) và ghi lại mọi request
 * để biết site thật sự gọi host nào, thay vì phải đọc/deobfuscate JS.
 *
 * Dùng: node netspy.js <url> [giây] [profile-dir]
 *   env: NETSPY_PROFILE, NETSPY_OUT
 * Ra: JSON {requests:[…], cookies:[…], title, url} + in bảng gọn ra stderr.
 *
 * Vì sao headful: nhiều site (Cloudflare/DDos-Guard) chặn headless ⇒ trang không load
 * ⇒ không thấy request nào. Xem termux-native/xnhau-login.sh để biết cách bật Xvnc.
 */
const fs = require('fs');

const HOME = process.env.HOME || '/data/data/com.termux/files/home';
const PW_PKG = process.env.NETSPY_PW_PKG || `${HOME}/lampac-run/.playwright/package`;
const CHROME = process.env.NETSPY_CHROME || `${HOME}/lampac-native/chrome/chrome-run.sh`;
const PROFILE = process.argv[4] || process.env.NETSPY_PROFILE || `${HOME}/lampac-native/netspy-profile`;
const OUT = process.env.NETSPY_OUT || `${HOME}/lampac-native/tmp/netspy.json`;
const BODY_MAX = Number(process.env.NETSPY_BODY_MAX || 250000);   // 1 body toi da
const TOTAL_MAX = Number(process.env.NETSPY_TOTAL_MAX || 12000000); // tong body luu ra
const BODY_DIR = OUT + '.d';

// Bấm thêm để lộ endpoint sort/filter: NETSPY_CLICK="css1||css2"
// hoặc NETSPY_CLICK_TEXT="Sắp xếp||Bộ lọc" (bấm theo chữ nhìn thấy).
//
// NETSPY_SWEEP=1|cum — vét HẾT control (tab/chip/filter, kể cả mục đang ẩn):
//   mở các menu gập trước, rồi bấm từng control và ghi request phát sinh + số item
//   trước/sau. `cum` = tick CỘNG DỒN (filter nhiều tầng) không hoàn tác.
const SWEEP = (process.env.NETSPY_SWEEP || '').trim();
const MAX_HITS = SWEEP ? 8000 : 400;
const URL_ARG = process.argv[2];
const WAIT = Math.max(5, Number(process.argv[3] || 20));

const MEDIA = /\.(m3u8|mpd|mp4|webm|mkv|ts|m4s|key)(\?|$)/i;
const APIish = /\/(api|ajax|player|video|stream|source|get|embed|media|play)\b/i;

const { chromium } = require(PW_PKG);
const log = (...a) => console.error('[netspy]', ...a);

(async () => {
  if (!URL_ARG) { console.error('dùng: netspy.js <url> [giây] [profile]'); process.exit(2); }
  fs.mkdirSync(PROFILE, { recursive: true });
  fs.mkdirSync(require('path').dirname(OUT), { recursive: true });
  fs.mkdirSync(BODY_DIR, { recursive: true });
  let savedBytes = 0, bodySeq = 0;

  const hits = [];
  const push = (o) => { if (hits.length < MAX_HITS) hits.push(o); };

  const ctx = await chromium.launchPersistentContext(PROFILE, {
    executablePath: CHROME,
    headless: false,
    viewport: { width: 1280, height: 900 },
    ignoreHTTPSErrors: true,
    args: ['--no-sandbox', '--disable-setuid-sandbox', '--disable-dev-shm-usage',
      '--no-first-run', '--disable-blink-features=AutomationControlled',
      // Giảm RAM (máy chỉ còn ~3G): tắt GPU/software raster, giới hạn renderer,
      // tắt dịch vụ nền. Đo lại: xem dòng "[x] ... s" và bộ nhớ trước/sau.
      '--disable-gpu', '--disable-software-rasterizer',
      '--disable-extensions', '--disable-background-networking', '--disable-sync',
      '--mute-audio', '--renderer-process-limit=2', '--no-zygote',
      '--disable-features=Translate,BackForwardCache,MediaRouter']
  });

  // NETSPY_COOKIE="a=b; c=d" → tiêm cookie (dùng cookie của module để xem trang member)
  const COOKIE = process.env.NETSPY_COOKIE || '';
  if (COOKIE) {
    const host = new URL(URL_ARG).hostname;
    const list = COOKIE.split(';').map(x => x.trim()).filter(Boolean).map(pair => {
      const i = pair.indexOf('=');
      return { name: pair.slice(0, i), value: pair.slice(i + 1), domain: host, path: '/' };
    }).filter(c => c.name && c.value !== undefined);
    await ctx.addCookies(list);
    log('tiêm', list.length, 'cookie cho', host);
  }

  const page = ctx.pages()[0] || await ctx.newPage();

  page.on('request', r => {
    const u = r.url();
    const t = r.resourceType();
    if (!(MEDIA.test(u) || t === 'xhr' || t === 'fetch' || t === 'media' || APIish.test(u))) return;
    const h = r.headers();
    push({
      kind: 'req', t, method: r.method(), url: u,
      referer: h['referer'] || '', cookie: h['cookie'] ? 'yes' : '',
      body: (r.postData() || '').slice(0, 2000)
    });
  });

  let docHtml = '';
  page.on('response', async r => {
    const u = r.url();
    if (!docHtml && r.request().resourceType() === 'document' && r.status() < 400) {
      try { docHtml = (await r.text()).slice(0, 4_000_000); } catch { }
    }
    if (!(MEDIA.test(u) || APIish.test(u) || r.request().resourceType() === 'xhr' || r.request().resourceType() === 'fetch')) return;
    const h = r.headers();
    const ct = h['content-type'] || '';
    let body = '', bodyFile = null;
    if (MEDIA.test(u)) body = '';                     // media: không đọc body
    else if (ct.match(/json|javascript|text|xml/i)) {
      try {
        const full = await r.text();
        body = full.slice(0, 4000);
        // Luu NGUYEN body ra file: sort/filter thuong nam trong JSON lon, cat 500 ky tu la mat.
        if (full.length > 4000 && savedBytes < TOTAL_MAX) {
          const name = String(++bodySeq).padStart(3, '0') + '-' +
            (u.replace(/^https?:\/\//, '').replace(/[^a-zA-Z0-9._-]+/g, '_').slice(0, 80)) +
            (ct.includes('json') ? '.json' : '.txt');
          bodyFile = require('path').join(BODY_DIR, name);
          const slice = full.slice(0, BODY_MAX);
          fs.writeFileSync(bodyFile, slice);
          savedBytes += slice.length;
        }
      } catch { }
    }
    push({
      kind: 'res', status: r.status(), url: u, method: r.request().method(),
      ct, len: h['content-length'] || '', loc: h['location'] || '',
      body: body.replace(/\s+/g, ' '), bodyFile
    });
  });

  // ── SWEEP ────────────────────────────────────────────────────────────────
  // KHÔNG đoán class của site: seed tối thiểu + dò NHÓM SIBLING LẶP ≥3 (row chip,
  // panel filter, tab, list item) → đó là "mảng" thật. Trang đổi thì quét lại.
  const SWEEP_WAIT = Number(process.env.NETSPY_SWEEP_WAIT || 1500);
  const SWEEP_MAX = Number(process.env.NETSPY_SWEEP_MAX || 40);
  const SWEEP_BUDGET = Number(process.env.NETSPY_SWEEP_BUDGET || 240000);
  const SWEEP_PANEL = process.env.NETSPY_SWEEP_PANEL || '';
  const SEED = 'a[href],button,input,select,summary,option,[role],[tabindex],[onclick],[aria-expanded]';

  const itemCount = () => page.evaluate(() => {
    let best = 0;
    for (const p of document.querySelectorAll('*')) {
      if (p.children.length < 3) continue;
      const by = new Map();
      for (const c of p.children) {
        const k = c.tagName + '|' + (typeof c.className === 'string' ? c.className.trim() : '');
        by.set(k, (by.get(k) || 0) + 1);
      }
      for (const v of by.values()) if (v > best) best = v;
    }
    return { repeat: best, links: document.querySelectorAll('a[href]').length };
  }).catch(() => ({ repeat: 0, links: 0 }));

  // cuộn hết trang để khối lazy / "xem thêm" render ra DOM
  const scrollAll = async () => {
    await page.evaluate(async () => {
      const h = document.body.scrollHeight;
      for (let y = 0; y < h; y += 900) { window.scrollTo(0, y); await new Promise(r => setTimeout(r, 90)); }
      window.scrollTo(0, 0);
    }).catch(() => { });
    await page.waitForTimeout(500);
  };

  // mở hết menu gập / panel ẩn — theo ARIA + chữ, KHÔNG theo class
  const expandAll = () => page.evaluate(() => {
    const TOGGLE = /^(bộ lọc|bộ lọc nâng cao|lọc|sắp xếp|thể loại|danh mục|thẻ|tags?|filters?|sort( by)?|more|xem thêm|show more|see more|see all|view all|xem tất cả|☰|⚙|⋯|…)$/i;
    let n = 0;
    for (const d of document.querySelectorAll('details')) if (!d.open) { d.open = true; n++; }
    for (const el of document.querySelectorAll('[aria-expanded="false"]')) { try { el.click(); n++; } catch { } }
    for (const el of document.querySelectorAll('a,span,div,li,label,button')) {
      if (n > 90) break;
      const t = (el.textContent || '').replace(/\s+/g, ' ').trim();
      if (!t || t.length > 26 || el.children.length > 2 || !TOGGLE.test(t)) continue;
      const a = el.closest('a[href]');
      const href = a && a.getAttribute('href');
      if (href && !href.startsWith('#')) continue;   // link thật → không bấm (tránh nhảy trang)
      try { el.click(); n++; } catch { }
    }
    return n;
  }).catch(() => 0);

  // quét control = seed + thành viên nhóm sibling lặp; đánh marker data-fpsw để bấm
  const scanPage = () => page.evaluate((a) => {
    const { SEED, panel } = a;
    const root = panel ? (document.querySelector(panel) || document) : document;
    const txt = (el) => String(el.getAttribute('aria-label') || el.getAttribute('title') ||
      ((el.tagName === 'INPUT' || el.tagName === 'OPTION') ? (el.value || '') : '') ||
      el.textContent || '').replace(/\s+/g, ' ').trim();

    // nhóm sibling lặp ≥3 = mảng của site (chip row / filter panel / tab / list)
    const groupEls = new Map();
    for (const p of root.querySelectorAll('*')) {
      if (p.children.length < 3) continue;
      const by = new Map();
      for (const c of p.children) {
        const k = c.tagName + '|' + (typeof c.className === 'string' ? c.className.trim() : '');
        if (!by.has(k)) by.set(k, []);
        by.get(k).push(c);
      }
      for (const arr of by.values()) {
        if (arr.length < 3) continue;
        let gl = '';
        const H = 'h1,h2,h3,h4,h5,h6,legend,header,[class*=title],[class*=head],[class*=heading]';
        const h = p.querySelector(':scope > h1,:scope > h2,:scope > h3,:scope > h4,:scope > h5,:scope > h6,:scope > legend,:scope > header,:scope > [class*=title],:scope > [class*=head],:scope > [class*=heading]');
        const prev = p.previousElementSibling;
        for (const cand of [h, (prev && prev.matches && prev.matches(H)) ? prev : null]) {
          if (!cand) continue;
          const t = txt(cand);
          if (t && t.length <= 40 && t !== document.title) { gl = t; break; }
        }
        if (!gl) gl = (p.getAttribute('aria-label') || p.id || '').replace(/[_-]+/g, ' ').trim().slice(0, 40);
        for (const c of arr) if (!groupEls.has(c)) groupEls.set(c, gl);
      }
    }

    const cand = [], seen = new Set();
    const pushEl = (el, fromGroup) => {
      if (cand.length >= 4000) return;
      if (el.querySelector(SEED)) return;            // wrapper chứa control thật
      let lb = txt(el) || (el.id || '').trim();
      if (!lb || lb.length > 60) return;
      lb = lb.slice(0, 60);
      const k = el.tagName + '\u0001' + lb + '\u0001' + (el.getAttribute('href') || '');
      if (seen.has(k)) return; seen.add(k);
      const cs = getComputedStyle(el);
      const hidden = !el.getClientRects().length || cs.display === 'none' || cs.visibility === 'hidden';
      cand.push({ el, label: lb, group: groupEls.get(el) || '', fromGroup: !!fromGroup,
        tag: el.tagName.toLowerCase(), href: el.getAttribute('href') || '', hidden });
    };
    for (const el of groupEls.keys()) pushEl(el, true);   // nhóm trước: giữ cờ fromGroup
    for (const el of root.querySelectorAll(SEED)) pushEl(el, false);
    // xếp theo độ "giống filter" (ngữ nghĩa URL/nhãn, KHÔNG theo class của site)
    const JUNK = /login|signup|register|premium|terms|privacy|dmca|support|about|contact|advertis|disclaimer|cookie|jobs|press/i;
    const TOGGLEW = /^(bộ lọc|lọc|sắp xếp|thể loại|danh mục|tags?|filters?|sort|more|xem thêm|show more|see all)$/i;
    cand.forEach((c) => {
      let sc = 0;
      if (c.group) sc += 3;
      if (c.fromGroup) sc += 2;
      if (/^(input|select|option)$/.test(c.tag)) sc += 2;
      if (/[?&](tag|tags|category|cat|genre|sort|order|filter|page)=/i.test(c.href)) sc += 2;
      if (TOGGLEW.test(c.label)) sc += 2;
      if (c.hidden) sc -= 6;   // ẩn vần sau; control đang thấy (filter thật) trước
      if (JUNK.test(c.href) || JUNK.test(c.label)) sc -= 4;
      if (c.label.length > 25) sc -= 1;
      c.score = sc;
    });
    cand.sort((x, y) => (y.score - x.score) || (x.hidden - y.hidden) || (x.label.length - y.label.length));
    return cand.slice(0, 500).map((c, n) => {
      try { c.el.setAttribute('data-fpsw', String(n)); } catch { }
      return { i: n, label: c.label, group: c.group, fromGroup: c.fromGroup,
        tag: c.tag, href: c.href, hidden: c.hidden };
    });
  }, { SEED, panel: SWEEP_PANEL }).catch(() => []);

  const clickIdx = async (i) => {
    const go = () => page.evaluate((i) => {
      const el = document.querySelector(`[data-fpsw="${i}"]`);
      if (!el) return false;
      try { el.scrollIntoView({ block: 'center' }); } catch { }
      try { el.click(); } catch { return false; }
      return true;
    }, i).catch(() => false);
    if (await go()) return true;
    await scanPage();            // trang đã đổi → quét lại + đánh marker mới
    return go();
  };

  const sweepOnce = async (mode) => {
    const started = Date.now();
    const base = await itemCount();
    const ctrls = await scanPage();
    log('sweep: quét', ctrls.length, 'control |', ctrls.filter(c => c.fromGroup).length,
      'thuộc nhóm |', ctrls.filter(c => c.hidden).length, 'ẩn');
    const steps = [];
    for (const c of ctrls) {
      if (steps.length >= SWEEP_MAX) { steps.push({ note: 'cắt: chạm NETSPY_SWEEP_MAX' }); break; }
      if (Date.now() - started > SWEEP_BUDGET) { steps.push({ note: 'cắt: chạm NETSPY_SWEEP_BUDGET' }); break; }
      // cum = chỉ tick control nằm trong nhóm cấu trúc hoặc ô chọn (filter cộng dồn)
      if (mode === 'cum' && !(c.fromGroup || /^(input|option|select)$/.test(c.tag))) continue;
      const url0 = page.url();
      const i0 = hits.length;
      const before = await itemCount();
      if (!(await clickIdx(c.i))) { steps.push({ ...c, fired: false }); continue; }
      await page.waitForTimeout(SWEEP_WAIT);
      const seenU = new Set(), api = [];
      for (const h of hits.slice(i0)) {
        if (h.kind !== 'res') continue;
        if (!/^https?:/.test(h.url)) continue;
        if (/\.(png|jpe?g|gif|webp|svg|css|woff2?|ttf|ico)(\?|$)/i.test(h.url)) continue;
        const k = h.method + h.url;
        if (seenU.has(k)) continue; seenU.add(k);
        api.push({ status: h.status, method: h.method, url: h.url,
          file: h.bodyFile ? require('path').relative(require('path').dirname(OUT), h.bodyFile) : null });
      }
      const after = await itemCount();
      steps.push({ ...c, fired: true, urlBefore: url0, urlAfter: page.url(),
        itemsBefore: before.repeat, itemsAfter: after.repeat, api });
      log('sweep', (c.group ? '[' + c.group + '] ' : '') + c.label + (c.hidden ? ' (hidden)' : ''),
        '→', api.length, 'req', api.map(a => a.status + ' ' + a.url.replace(/^https?:\/\/[^/]+/, '')).join(' | ').slice(0, 200),
        `| items ${before.repeat}→${after.repeat}`);
      if (mode !== 'cum') {        // trả về trạng thái cũ để control sau không cộng dồn
        if (page.url() !== url0) {
          await page.goBack({ waitUntil: 'domcontentloaded', timeout: 20000 })
            .catch(() => page.goto(url0, { waitUntil: 'domcontentloaded', timeout: 20000 }).catch(() => { }));
          await page.waitForTimeout(700);
          await expandAll(); await page.waitForTimeout(400);
        } else {
          await clickIdx(c.i);     // bấm lần 2 = bỏ chọn chip/checkbox
          await page.waitForTimeout(400);
        }
      }
    }
    const groups = {};
    for (const c of ctrls) if (c.group) groups[c.group] = (groups[c.group] || 0) + 1;
    return { mode: mode === 'cum' ? 'cum' : 'single', sweeps: steps.length,
      controls: ctrls.length, groups, base, steps };
  };

  await page.goto(URL_ARG, { waitUntil: 'domcontentloaded', timeout: 60000 }).catch(e => log('goto:', e.message));
  // bấm nút play nếu có, để player thật sự gọi stream
  await page.waitForTimeout(2500);
  // ưu tiên player CHÍNH (video thật), tránh bấm nhầm banner quảng cáo
  for (const sel of ['.player video', '.video-wrap video', '.video-box video', '#player video',
                     '.kt_player', '#kt_player', '.fp-play', '.play-button', '.poster',
                     'video', '.vjs-big-play-button', '.plyr__control--overlaid']) {
    try {
      const el = page.locator(sel).first();
      if (await el.count()) { await el.click({ timeout: 1500, force: true }); log('click', sel); break; }
    } catch { }
  }
  await page.waitForTimeout(WAIT * 1000);

  const clicks = (process.env.NETSPY_CLICK || '').split('||').map(x => x.trim()).filter(Boolean);
  const clickTexts = (process.env.NETSPY_CLICK_TEXT || '').split('||').map(x => x.trim()).filter(Boolean);

  for (const sel of clicks) {
    try {
      const el = page.locator(sel).first();
      if (await el.count()) { await el.click({ timeout: 2500, force: true }); log('click(sel)', sel); await page.waitForTimeout(2500); }
      else log('click(sel) miss', sel);
    } catch (e) { log('click(sel) fail', sel, e.message); }
  }

  for (const txt of clickTexts) {
    try {
      const el = page.getByText(txt, { exact: false }).first();
      if (await el.count()) { await el.click({ timeout: 2500, force: true }); log('click(text)', txt); await page.waitForTimeout(2500); }
      else log('click(text) miss', txt);
    } catch (e) { log('click(text) fail', txt, e.message); }
  }

  if (clicks.length || clickTexts.length)
    await page.waitForTimeout(3000);

  let sweep = null;
  if (SWEEP) {
    const tSweep = Date.now();
    await scrollAll();                            // lộ khối lazy trước khi quét
    await expandAll(); await page.waitForTimeout(800);
    await expandAll(); await page.waitForTimeout(600);   // mở 2 vòng: menu lồng menu
    sweep = await sweepOnce(SWEEP === 'cum' ? 'cum' : 'single');
    fs.writeFileSync(OUT + '.sweep.json', JSON.stringify(sweep, null, 1));
    log('sweep xong:', sweep.sweeps + '/' + sweep.controls, 'control trong',
      ((Date.now() - tSweep) / 1000).toFixed(0), 's');
  }

  log('docHtml len =', docHtml.length, '| video_url:', docHtml.includes('video_url'),
      '| acctoken:', docHtml.includes('acctoken'), '| no-player:', docHtml.includes('no-player'));
  const cookies = (await ctx.cookies()).map(c => `${c.name}=${c.value}`).join('; ');
  const title = await page.title().catch(() => '');

  // link nhúng trong JS inline (kiểu KVS `video_url: '…'`, `file:`, `sources:`) —
  // nhiều site không gọi XHR mà chỉ khai báo biến rồi player mới fetch.
  const inlineLinks = await page.evaluate((html) => {
    if (!html) return [];
    const re = /(?:video_url|video_alt_url|file|hls|source|stream)\s*[:=]\s*['"]([^'"\s]{20,400})['"]/gi;
    const out = new Set(); let m;
    while ((m = re.exec(html)) !== null) {
      if (/\.(mp4|m3u8|mpd|webm)|acctoken|\/get_file\//i.test(m[1])) out.add(m[1]);
      if (out.size > 25) break;
    }
    return [...out];
  }, docHtml || '').catch(() => []);

  // src khai báo trong DOM — nhiều site giấu link ở đây thay vì gọi XHR
  const domMedia = await page.evaluate(() => Array.from(document.querySelectorAll('video, source'))
    .map(v => v.currentSrc || v.src || '').filter(Boolean)).catch(() => []);

  // in bảng gọn: chỉ dòng đáng đọc
  const seen = new Set();
  for (const h of hits) {
    const k = h.kind + h.url;
    if (seen.has(k)) continue;
    seen.add(k);
    if (h.kind === 'res' && h.status >= 300 && h.status < 400)
      log(h.status, '→', h.loc.slice(0, 110) || '(redirect)');
    else if (MEDIA.test(h.url))
      log((h.status || '') + (h.ct ? ' ' + h.ct : ''), h.url.slice(0, 150));
  }

  // Tóm tắt API: endpoint + tham số query/body (sort/filter/order/tag...).
  const api = {};
  for (const h of hits) {
    if (h.kind !== 'res') continue;
    let p;
    try { p = new URL(h.url); } catch { continue; }
    const key = (h.method || 'GET') + ' ' + p.pathname;
    if (!api[key]) api[key] = { method: h.method || 'GET', url: p.origin + p.pathname, params: {}, files: [], status: h.status, ct: h.ct };
    for (const [k, v] of p.searchParams) {
      if (!api[key].params[k]) api[key].params[k] = [];
      if (api[key].params[k].length < 4 && !api[key].params[k].includes(v)) api[key].params[k].push(v);
    }
    if (h.bodyFile) api[key].files.push(require('path').relative(require('path').dirname(OUT), h.bodyFile));
  }
  const SORTISH = /sort|order|filter|tag|cat|genre|order_by|orderby|dir/i;
  const summary = Object.entries(api).map(([k, v]) => ({
    endpoint: k, status: v.status, ct: v.ct,
    keys: Object.keys(v.params),
    sortish: Object.keys(v.params).filter(x => SORTISH.test(x)),
    params: v.params, files: v.files.slice(0, 3)
  })).sort((a, b) => (b.sortish.length - a.sortish.length) || (b.keys.length - a.keys.length));

  for (const x of summary.slice(0, 40)) {
    if (!x.keys.length && !x.files.length) continue;
    log('API', x.endpoint, x.sortish.length ? '★' + x.sortish.join(',') : '', x.keys.slice(0, 12).join(','),
        x.files.length ? '| body:' + x.files[0] : '');
  }
  fs.writeFileSync(OUT + '.api.json', JSON.stringify(summary, null, 1));
  fs.writeFileSync(OUT, JSON.stringify({ url: URL_ARG, title, cookies, inlineLinks, domMedia, sweep, requests: hits }, null, 1));
  if (process.env.NETSPY_DUMP_HTML) fs.writeFileSync(OUT + '.html', docHtml || '');
  console.log(JSON.stringify({
    ok: true, title, out: OUT,
    sweep: sweep ? OUT + '.sweep.json' : null,
    inlineLinks,
    domMedia,
    media: [...new Set(hits.filter(h => MEDIA.test(h.url)).map(h => h.url))].slice(0, 12)
  }));
  await ctx.close();
  process.exit(0);
})().catch(e => { console.error('FATAL', e && e.message); process.exit(1); });
