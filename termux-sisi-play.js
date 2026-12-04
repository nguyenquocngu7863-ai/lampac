#!/usr/bin/env node
/* termux-sisi-play.js <alias> [out.png] — kiểm tra "phát được" bằng CHÍNH player của app.
 *
 * Cách làm (đúng đường app đi khi user bấm Enter vào card SISI):
 *   1. mở link SISI trực tiếp trong Chrome thật (Xvnc): /?url=<host>/<alias>&component=sisi_view_lampac
 *   2. lấy danh sách + /<alias>/vidosik?json=true  -> qualitys thật
 *   3. gọi Lampa.Player.play({url, quality})  (đúng cái plugin gọi)
 *   4. đọc <video>: readyState / currentTime / duration / error, chụp ảnh màn hình
 *
 * Kết luận in ra là KỸ THUẬT (player có decode được không). "Phát được" trên máy user
 * vẫn cần user xác nhận.
 *
 * Exit: 0 = player decode được (readyState>=2, không lỗi), 1 = FAIL.
 */
const { chromium } = require(process.env.NETSPY_PW_PKG || (process.env.HOME + '/lampac-run/.playwright/package'));

const ALIAS = process.argv[2] || 'sxyprn';
const OUT = process.argv[3] || `${process.env.HOME}/lampac-native/tmp/player-${ALIAS}.png`;
const BASE = process.env.SISI_BASE || 'http://127.0.0.1:9118';
const CHROME = process.env.NETSPY_CHROME || (process.env.HOME + '/lampac-native/chrome/chrome-run.sh');
const PROFILE = process.env.HOME + '/lampac-native/tmp/opencode/one-profile';
const sleep = ms => new Promise(r => setTimeout(r, ms));

(async () => {
  const ctx = await chromium.launchPersistentContext(PROFILE, {
    executablePath: CHROME, headless: false,
    viewport: { width: 1280, height: 860 }, ignoreHTTPSErrors: true,
    args: ['--no-sandbox', '--autoplay-policy=no-user-gesture-required', '--mute-audio', '--disable-gpu']
  });
  const page = ctx.pages()[0] || await ctx.newPage();

  // chọn ngôn ngữ nếu là lần đầu (profile mới)
  await page.goto(BASE + '/', { waitUntil: 'domcontentloaded', timeout: 20000 }).catch(() => {});
  await sleep(2500);
  await page.evaluate(() => { const el = document.querySelector('.lang__selector-item'); if (el) el.click(); }).catch(() => {});

  const url = `${BASE}/?url=${encodeURIComponent(BASE + '/' + ALIAS)}&title=${ALIAS}&component=sisi_view_lampac&page=1`;
  await page.goto(url, { waitUntil: 'domcontentloaded', timeout: 20000 }).catch(e => console.error('goto', e.message));
  await sleep(6000);

  const res = await page.evaluate(async ({ alias, base }) => {
    const acc = u => u + (u.includes('?') ? '&' : '?') + 'box_mac=lampac&uid=lampac';
    const list = await fetch(acc(base + '/' + alias)).then(r => r.json());
    if (!list.list || !list.list.length) return { err: 'list rỗng' };
    const vd = String(list.list[0].video || '');
    const vdUrl = vd.startsWith('http') ? vd : base + '/' + vd.replace(/^\/+/, '');
    const got = await fetch(acc(vdUrl)).then(r => r.json());
    const q = got.qualitys || {};
    const u = q[Object.keys(q)[0]];
    if (!u) return { err: 'không có qualitys', got: Object.keys(got) };
    Lampa.Player.play({ title: 'probe ' + alias, url: u, quality: q });
    return { first: (list.list[0].name || '').slice(0, 60), url: u.slice(0, 180) };
  }, { alias: ALIAS, base: BASE }).catch(e => ({ err: String(e).slice(0, 180) }));

  await sleep(10000);
  await page.screenshot({ path: OUT });

  const st = await page.evaluate(() => {
    const v = document.querySelector('video');
    return v ? {
      n: document.querySelectorAll('video').length,
      src: (v.currentSrc || v.src || '').slice(0, 160),
      rs: v.readyState, ns: v.networkState,
      t: Math.round(v.currentTime * 10) / 10,
      d: isFinite(v.duration) ? Math.round(v.duration) : null,
      err: v.error ? { code: v.error.code, msg: v.error.message } : null
    } : { n: 0 };
  }).catch(() => ({ n: 0 }));

  const ok = st.n > 0 && st.rs >= 2 && !st.err;

  console.error('module   :', ALIAS);
  console.error('qualitys :', res.url || res.err);
  console.error('video    :', JSON.stringify(st));
  console.error('anh      :', OUT);
  console.error(ok ? '=> PLAYER DECODE DUOC (chua phai user xac nhan)' : '=> FAIL');

  await ctx.close();
  process.exit(ok ? 0 : 1);
})().catch(e => { console.error('FATAL', e.message); process.exit(1); });
