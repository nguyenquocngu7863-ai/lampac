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
  const push = (o) => { if (hits.length < 400) hits.push(o); };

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
  fs.writeFileSync(OUT, JSON.stringify({ url: URL_ARG, title, cookies, inlineLinks, domMedia, requests: hits }, null, 1));
  if (process.env.NETSPY_DUMP_HTML) fs.writeFileSync(OUT + '.html', docHtml || '');
  console.log(JSON.stringify({
    ok: true, title, out: OUT,
    inlineLinks,
    domMedia,
    media: [...new Set(hits.filter(h => MEDIA.test(h.url)).map(h => h.url))].slice(0, 12)
  }));
  await ctx.close();
  process.exit(0);
})().catch(e => { console.error('FATAL', e && e.message); process.exit(1); });
