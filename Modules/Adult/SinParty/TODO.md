# SinParty — TODO (module cam)

Trạng thái 2026-12-06: **ĐÃ XONG v1** (list/stream/popup/menu 62 danh mục, test PASS).
Còn lại (tuỳ nhu cầu): search (site không có API), segment gay/trans/couples (dùng schema cũ, cần map).

## Đã đo được (không cần làm lại)

- Host: `https://sinparty.com` (SSR Next-like), API: `https://api.sinparty.com`
- **List**: `GET /v2/web/live-cams/web-rtc?so=has_straight&per_page=24&gender[]=f&page=1`
  - `data.items[]`: `Nickname`, `PerformerId`, `Thumbnail`, `Snapshot`,
    `LiveStatus`, `HD`, `Rating`, `Stars`, `Country`, `Age`, `Headline`,
    `StatusKey` (freechat/…), `OnBreak`, `GoldShow`, `InExclusiveShow`
  - `data.total` = tổng model (vd 1272). Home có 4 segment: `girls`, `gay`,
    `trans`, `couples` (đổi `gender[]` + path: `/`, `/gay`, `/trans`, `/couples`).
- **Trang model**: `https://sinparty.com/live/<nickname>`
  - có `window.__BL_ROOM_BOOTSTRAP__` (JSON, có `player.guestStreamUrl` = null
    lúc SSR, `roomCard`, `performer`, `follow`, `auth`)
- **Stream (HLS)**: base `https://manifest-server.naiadsystems.com/live`
  - URL thật bắt được từ Chrome:
    `https://manifest-server.naiadsystems.com/live/<guid>.m3u8?abr=ew1&ns=icfrooms&rsrc=magneton:8323&btk=<token>&d=<json>`
  - segment: `https://ew1-10.nginxborder-server.naiadsystems.com/p/8313/hls/live/<guid>_2300_1280x720_128/index.m3u8?ns=icfrooms&btk=<token>&abr=ew1`
  - ⇒ backend là **ICF/ImLive (magneton)**; `btk` là token phiên khách.
- **Filters**: `GET /v2/web/live-cams/list/filters` (age/bodyhair/… → dựng menu filter).
- File cache: `~/lampac-native/tmp/capture/sinparty.com/`,
  `~/lampac-native/tmp/capture/api.sinparty.com/`,
  `~/lampac-native/tmp/capture/content.spmediacdn.com/{app-shell,common}.js`
  (netspy: `sinparty.com/netspy.json` — 105 request, có manifest + segment).

## Fix 2026-12-06 — người xem chỉ hiện vài card

- Nguyên nhân: schema `ctr_fixed_v1` (phần lớn item) không có `viewers`; module cũ chỉ đọc `viewers`.
- Fix: `Service.Playlist(..., extraViewers)` + `Controller.ViewersAsync` lấy `viewCount` từ manifest ICF
  (`s:<Nickname>.json`), 6 request song song, cache `cacheTime(1)`; icon đổi 👁 → 👤 như web.
- Đo: `/sinparty` 24/24 card có số (cold 2.5 s, warm 8 ms), `pg=2` 24/24.

## Việc còn lại (thứ tự làm)

1. Tìm endpoint sinh `guestStreamUrl`/`btk`:
   - ứng viên trong app-shell.js: `/v2/web/live-cams/stream/`,
     `/v2/web/live-cams/web-rtc/bl/<slug>`, `/v2/web/live-cams/bl/<slug>/…`
   - grep tiếp `app-shell.js` (2.4 MB) quanh các path đó, xem method + params
     (`PerformerId`/`slug`/`roomSlug`).
2. Xác minh HLS chạy **server-side** (curl_cffi) không cần cookie trình duyệt:
   manifest 200 + segment 200; nếu bắt buộc cookie thì lấy cookie khách từ trang model.
3. Viết module `Modules/Adult/SinParty/`:
   - `Service.cs`: parse list JSON, mapping PlaylistItem (`video` =
     `sinparty/vidosik?uri=<slug>`, `picture` = Snapshot/Thumbnail)
   - `Controller.cs`: `/sinparty` (segment: girls/gay/trans/couples + pg),
     `/sinparty/vidosik` (→ qualitys HLS), `/sinparty/video.m3u8` (streamproxy),
     `/sinparty/genres` (popup: Country/Tags/Filters)
   - Menu: Tìm kiếm (`/v2/web/live-cams/search`? cần kiểm) + submenu segment/filters
   - Không có sort thật → bỏ dòng 2.
4. `csc/check.sh` → copy sang `~/lampac-run/module/Adult/SinParty/` → restart.
5. `termux-module-test.sh sinparty --full` + `sisi-play.sh sinparty` (cam live:
   readyState 4 là đủ; duration 0/inf là bình thường).
6. README + commit/push.

## Bẫy cần nhớ

- Cam site: model có thể offline/private → vidosik phải trả lỗi mềm, không 500.
- `per_page` tối đa ~100 (site dùng 100). Thumbnail host `imagetransform.icfcdn.com`
  có thể chặn Referer → cần `headers_image`.
- Không dùng link affiliate trong URL user đưa (`?linkId=...`), chỉ dùng domain gốc.

## Tắt 2026-12-06

- `manifest.json`: `"enable": false` (bật lại = true + `lampac nreload SinParty`).
- Lý do: site ít phòng/ít view (đa số 1-8 người xem), trùng chủ đề Stripchat/Chaturbamate nhưng kém hơn.
- Bài học chi tiết: xem README §"Bài học".
