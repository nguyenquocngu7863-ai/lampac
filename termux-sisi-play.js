// termux-sisi-play.js — test 1 module SISI qua CHÍNH web app Lampac (Chrome thật trên Xvnc):
//   mở app -> vào component sisi_view_lampac -> bấm card đầu -> bắt console/network/video.
// Dùng: node termux-sisi-play.js <alias> [baseUrl] [outJson]
// Kết luận in ra là KỸ THUẬT (player có nhận source và tải được byte đầu hay không).
// "Phát được" trên app thật vẫn do user xác nhận.
const fs = require('fs');
const PKG = process.env.NETSPY_PW_PKG || (process.env.HOME + '/lampac-run/.playwright/package');
const { chromium } = require(PKG);

const ALIAS = process.argv[2] || 'sxyprn';
const BASE = (process.argv[3] || 'http://127.0.0.1:9118').replace(/\/$/, '');
const OUT = process.argv[4] || `${process.env.HOME}/lampac-native/tmp/sisi-play-${ALIAS}.json`;
const CHROME = process.env.NETSPY_CHROME;
const PROFILE = `${process.env.HOME}/lampac-native/netspy-profile`;

const ev = [];
const push = o => { ev.push(o); console.error('[sisi]', JSON.stringify(o).slice(0, 220)); };
const sleep = ms => new Promise(r => setTimeout(r, ms));

(async () => {
  const ctx = await chromium.launchPersistentContext(PROFILE, {
    executablePath: CHROME, headless: false,
    viewport: { width: 1280, height: 860 }, ignoreHTTPSErrors: true
  });
  const page = ctx.pages()[0] || await ctx.newPage();

  page.on('console', m => push({ k: 'console', t: m.type(), x: m.text().slice(0, 300) }));
  page.on('pageerror', e => push({ k: 'pageerror', x: String(e).slice(0, 250) }));
  page.on('requestfailed', r => push({ k: 'reqfail', url: r.url().slice(0, 240), err: (r.failure() || {}).errorText }));
  page.on('response', r => {
    const u = r.url();
    if (!/vidosik|\/proxy\/|(?:^|\/)(sisi|sxyprn)|cdn8|trafficdeposit|workers\.dev/i.test(u)) return;
    const h = r.headers();
    push({ k: 'res', status: r.status(), t: r.request().resourceType(), ct: h['content-type'] || '', cr: h['content-range'] || '', url: u.slice(0, 220) });
  });

  await page.goto(BASE + '/', { waitUntil: 'domcontentloaded', timeout: 40000 }).catch(e => push({ k: 'goto', x: e.message }));

  // onboarding lần đầu: chọn ngôn ngữ nếu có
  await sleep(6000);
  const lang = await page.evaluate(() => {
    const it = document.querySelector('.selector.lang__selector-item');
    if (!it) return null;
    it.click();
    return it.textContent.trim();
  }).catch(() => null);
  if (lang) { push({ k: 'lang', x: lang }); await sleep(3000); }
  else push({ k: 'lang', x: null });

  // chờ Lampa sẵn sàng
  await page.waitForFunction(() => window.Lampa && window.Lampa.Activity && window.Lampa.Player, null, { timeout: 20000 })
    .catch(e => push({ k: 'lampa-wait', x: e.message }));

  // mở đúng component của module
  const nav = await page.evaluate(({ alias, base }) => {
    try {
      Lampa.Activity.push({ component: 'sisi_view_lampac', url: base + '/' + alias, title: alias, page: 1 });
      return 'pushed';
    } catch (e) { return 'ERR ' + e.message; }
  }, { alias: ALIAS, base: BASE }).catch(e => 'evalERR ' + e.message);
  push({ k: 'nav', x: nav });

  // chờ grid
  await page.waitForSelector('.card', { timeout: 20000 }).catch(e => push({ k: 'grid-wait', x: e.message }));
  await sleep(1500);

  const grid = await page.evaluate(() => {
    const cs = [...document.querySelectorAll('.card')].filter(c => { const r = c.getBoundingClientRect(); return r.width > 40 && r.height > 40; });
    return { count: cs.length, first: cs[0] ? (cs[0].textContent || '').trim().slice(0, 60) : null };
  }).catch(e => ({ err: e.message }));
  push({ k: 'grid', ...grid });

  const click = await page.evaluate(() => {
    const all = [...document.querySelectorAll('.card')].filter(c => { const r = c.getBoundingClientRect(); return r.width > 40 && r.height > 40; });
    // card cua module SISI co poster qua /proxyimg (anh site), card Lampa/Premiere thi khong
    const sisi = all.filter(c => c.querySelector('img[src*="/proxyimg"],img[src*="sisi"]'));
    const c = sisi[0] || all[all.length - 1];
    if (!c) return null;
    c.click();
    return (c.textContent || '').trim().replace(/\s+/g, ' ').slice(0, 50) + ' | sisi=' + sisi.length;
  }).catch(e => 'ERR ' + e.message);
  push({ k: 'click', x: click });

  // Lampa dieu khien bang ban phim (remote). Click DOM khong goi onEnter -> gui Enter.
  const press = async (key, code) => {
    await page.evaluate((key, code) => {
      const opt = { key, code, keyCode: code, which: code, bubbles: true, cancelable: true };
      document.dispatchEvent(new KeyboardEvent('keydown', opt));
      document.dispatchEvent(new KeyboardEvent('keyup', opt));
    }, key, code).catch(() => {});
  };
  await sleep(1200);
  let opened = false;
  for (let i = 0; i < 3 && !opened; i++) {
    await press('Enter', 13);
    await sleep(1800);
    opened = await page.evaluate(() => !!document.querySelector('video'));
  }
  if (!opened) {
    const overlay = await page.evaluate(() => [...document.querySelectorAll('[class*=player],[class*=full-start],[class*=modal]')].map(e => (e.className || '').toString().slice(0, 50)).slice(0, 6));
    push({ k: 'no-player', overlay });
  }
  await page.screenshot({ path: OUT.replace(/\.json$/, '.png') }).catch(() => {});

  // ---- BUOC QUYET DINH: lay qualitys THAT tu module roi gan vao <video> trong chinh browser ----
  const probe = await page.evaluate(async ({ alias, base }) => {
    const withAcc = u => u + (u.includes('?') ? '&' : '?') + 'box_mac=lampac&uid=lampac';
    try {
      const list = await fetch(withAcc(base + '/' + alias)).then(r => r.json());
      if (!list.list || !list.list.length) return { err: 'empty list' };
      const item = list.list[0];
      const vd = String(item.video || '');
      const vdUrl = vd.startsWith('http') ? vd : (base + '/' + vd.replace(/^\/+/, ''));
      const got = await fetch(withAcc(vdUrl), { headers: { accept: 'application/json' } }).then(r => r.json());
      const q = got.qualitys || {};
      const url = q[Object.keys(q)[0]];
      if (!url) return { err: 'no qualitys', got: Object.keys(got) };
      const el = document.createElement('video');
      el.muted = true; el.playsInline = true; el.style.cssText = 'position:fixed;left:0;top:0;width:2px;height:2px';
      document.body.appendChild(el);
      const res = { qualitysKeys: Object.keys(q), url: url.slice(0, 260) };
      const done = new Promise(r => {
        el.addEventListener('loadedmetadata', () => r('loadedmetadata'), { once: true });
        el.addEventListener('error', () => r('error'), { once: true });
        setTimeout(() => r('timeout'), 15000);
      });
      el.src = url;
      el.load();
      const what = await done;
      res.event = what;
      res.readyState = el.readyState;
      res.duration = isFinite(el.duration) ? el.duration : null;
      res.videoWidth = el.videoWidth;
      res.err = el.error ? { code: el.error.code, message: el.error.message } : null;
      res.currentSrc = (el.currentSrc || el.src || '').slice(0, 260);
      try { await el.play(); res.playOk = true; } catch (e) { res.playOk = false; res.playErr = String(e).slice(0, 160); }
      await new Promise(r => setTimeout(r, 2500));
      res.readyStateAfter = el.readyState;
      res.currentTime = el.currentTime;
      el.remove();
      return res;
    } catch (e) { return { err: String(e).slice(0, 200) }; }
  }, { alias: ALIAS, base: BASE }).catch(e => ({ evalErr: String(e).slice(0, 200) }));
  push({ k: 'probe', ...probe });

  await sleep(9000);

  const st = await page.evaluate(() => {
    const v = document.querySelector('video');
    const srcs = v ? [...v.querySelectorAll('source')].map(s => (s.src || '').slice(0, 240)) : [];
    return {
      hasVideo: !!v,
      currentSrc: v ? (v.currentSrc || v.src || '').slice(0, 300) : null,
      readyState: v ? v.readyState : null,
      networkState: v ? v.networkState : null,
      paused: v ? v.paused : null,
      duration: v && isFinite(v.duration) ? v.duration : null,
      error: v && v.error ? { code: v.error.code, message: v.error.message } : null,
      srcs
    };
  }).catch(e => ({ evalErr: e.message }));
  push({ k: 'video', ...st });

  const streams = ev.filter(e => e.k === 'res' && (/\/proxy\/|vidosik|cdn8|trafficdeposit|workers\.dev/i.test(e.url)));
  const fails = ev.filter(e => e.k === 'reqfail');
  fs.writeFileSync(OUT, JSON.stringify({ alias: ALIAS, base: BASE, nav, grid, click, video: st, streams, fails, events: ev }, null, 1));

  console.error('\n=== TOM TAT ===');
  console.error('module      :', ALIAS);
  console.error('grid cards  :', grid && grid.count);
  console.error('video tag   :', st.hasVideo, '| readyState', st.readyState, '| networkState', st.networkState);
  console.error('src         :', st.currentSrc);
  console.error('video.error :', JSON.stringify(st.error));
  console.error('PROBE       :', JSON.stringify({ event: probe.event, readyState: probe.readyState, duration: probe.duration, w: probe.videoWidth, err: probe.err, playOk: probe.playOk, url: probe.url }).slice(0, 500));
  console.error('stream res  :', streams.map(s => s.status + ' ' + (s.ct || '') + ' ' + s.url.slice(0, 90)).join(' || ') || '(khong co)');
  console.error('reqfail     :', fails.map(f => f.err + ' ' + f.url.slice(0, 70)).join(' || ') || '(khong co)');
  console.error('json        :', OUT);
  await ctx.close();
})().catch(e => { console.error('FATAL', e && e.message); process.exit(1); });
