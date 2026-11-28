# Javtiful (javtiful.com)

Module Adult route `javtiful`, displayindex 19. Nhóm SISI chuẩn static-parse (khuôn Vlxx):
`httpHydra` + regex, **không Playwright, không hook global**.
Công thức player: skill `lampac-deobfuscate` (MP4 direct, không cần giải mã).

## Route

| route | việc |
|---|---|
| `javtiful?c=<path>&pg=N&sort=X` | danh sách + menu (mặc định feed `/vn/foryou`) |
| `javtiful?search=<kw>` | tìm kiếm (`GET /vn/search?q=<slug lowercase>`) |
| `javtiful/vidosik?uri=<detailUrl>` | liệt kê server (`json=true` → `{MP4: url}`) |
| `javtiful/video?uri=<detailUrl>&q=MP4` | proxy stream (thiếu `q` → 503 sạch, không 500) |

## Cấu trúc site

- Home `/vn` **không phân trang** (`?page=` bị bỏ qua) → module dùng feed `/vn/foryou`.
- Section (đều `?page=N`): `/vn/foryou`, `/vn/censored`, `/vn/uncensored`, `/vn/reducing-mosaic`.
- Category: `/vn/category/{slug}?page=N` (+ `sort=popular|popular_today|popular_week|popular_month|most_viewed|most_liked`).
- Kênh: `/vn/channel/{slug}?page=N`; danh sách kênh `/vn/channels?page=N` (14 trang).
- Search: `/vi/search?q={slug}&page=N` — **slug lowercase** (query HOA từng trả 502).
- Video: `/vn/video/{id}/{slug}`.

### ⚠️ Đổi cơ chế 2026-10-17 — site thay design system, class cũ = 0

| cũ (hỏng) | mới |
|---|---|
| `<article class="front-video-card">` | `<article class="video-card" data-recommendation-id=…>` |
| `a.front-video-thumb` | `a.video-card__thumbnail` |
| `a.front-video-title` | `a.video-card__title` (title vẫn là **text trong thẻ**, không phải attr) |
| `a.front-collection-card-link` + `strong.front-collection-title` | `a.directory-card__link` + `strong.directory-card__name` |

- `data-front-lazy-src` (poster) và `data-front-video-preview-src` (preview mp4) **giữ nguyên**.
- **Mới: thẻ quảng cáo** `<article class="video-card video-card--partner">` — `href` ra ngoài
  (`t.fluxtrck.site`) → tách article theo `<article class="` rồi lọc bằng href `/vn/video/`.
- Trang list còn có container `data-endpoint="/vn/foryou/impressions"` + `data-token` (feed gợi ý
  phía client) — **không cần**, server vẫn render + phân trang bình thường.

### Card — 3 slot (đo 2026-11-28)

```html
<span class="video-card__details"><strong>FHD</strong>02:16:24</span>
```

→ `quality` = `<strong>` (`FHD`/`HD`), `time` = phần text sau `</strong>` (`02:16:24`).
Trước 2026-11-28 module chỉ bỏ qua khối này nên JSON trả `null` cả hai; nay 23/23 cả hai
(related-grid cũng parse cùng khối).

## Danh mục

- `Thể loại`: **hardcode 21 genre** (`?c=category/{slug}`) — không phụ thuộc parse, không hỏng khi site đổi class.
- `Kênh`: lấy động từ `/vn/channels` (314 kênh / 14 trang), cắt trang nếu > 20.
- `Kiểm duyệt`: Có che / Không che / Giảm mosaic; `Danh sách khác`: Mới nhất / JAVMost.

## Server + player

- `<source src="https://fast-stream.jav.si/p/…">` = **MP4 direct** (HEAD: 200, hỗ trợ `Range`).
- 1 quality duy nhất → `{MP4: url}` → `/javtiful/video` → `HostStreamProxy` kèm
  `Referer: https://javtiful.com/` + `Origin`.
- Poster: `poster` của thẻ `<video>` (relative → prefix host).

## Số đo (2026-10-17, sau khi site đổi design)

| thứ | giá trị |
|---|---|
| item/trang | **23 phim + 1 thẻ QC** (mọi nguồn: foryou, censored, uncensored, category, channel, search) |
| `/vn/channels` | 24 kênh/trang, **14 trang**, tổng 314 |
| foryou p1/p2 (site raw) | overlap **0** |
| foryou p1/p2 (qua module) | overlap **~1** — p1 đã nằm cache 10p còn p2 vừa fetch, feed gợi ý **trôi** giữa 2 thời điểm. Không phải lỗi parse (cache key có `pg`) |
| player | `GET /javtiful/video?…&q=MP4` → 200, magic `ftypisom`, `video/mp4` |

## Đã biết là lỗi site / lỗi vận hành

- **List lặp page (fix 2026-11-02)**: `JavtifulTo.Uri()` bỏ quên `pg` ở nhánh search →
  `?q=x` cho mọi trang, mà cache key lại có `pg` nên **trang 2, 3… trả y trang 1**
  (vuốt trang không ra phim mới). Dạng đúng của site là `/vi/search?q=<slug>&page=N`
  — `page` đứng **sau** `q`. Đo sau fix: `search=solowork` p1∩p2∩p3 = 0,
  `category/married-woman` p1∩p2∩p3 = 0.
- **KHÔNG dedupe bản `-reducing-mosaic`**: site up 2 bản cho cùng phim (bản gốc + bản giảm
  mosaic), 2 `href`/2 id, `title` giống nhau nhưng **là 2 phim khác nhau và site có badge
  chú thích**. Đây không phải lỗi lặp — giữ nguyên cả 2 (đã thử dedupe theo title rồi bỏ).
- Gọi dồn dập → site trả **503 `playlists`** ở module (raw vẫn 200) hoặc **SSL abort** ở curl.
  Chờ vài phút là hết; không phải lỗi parse.
- Thiếu `q` ở `/javtiful/video` trước đây ném exception → **500**; đã guard thành 503.

## Vận hành

- List cache 10p, resolve cache 20p (`hybridCache`), cache key `javtiful:{search}:{c}:{sort}:{pg}`.
- Copy `.cs` vào `~/lampac-run/module/Adult/Javtiful/` + restart, **không cần `dotnet build`**.
- Verify: `/javtiful` 23 item, `/javtiful?c=censored` 23, `vidosik` ra `MP4`, `/video?q=MP4` 200 `ftyp`.

## Player moi (2026-10-21) - lazy playback + ticket

Site bo `<source src>` khoi HTML. Trang chi con JSON config trong `<script>`:

```json
"playback": { "endpoint": "/vn/video/114252/playback", "ticket": "p1.114252.0.<ts>.<hex>.<hex>" }
```

Client `/assets/front/js/watch-player.js` lam dung 1 request:

```
POST {endpoint}
Content-Type: application/x-www-form-urlencoded;charset=UTF-8
Accept: application/json
X-Requested-With: XMLHttpRequest
body: ticket=<urlencode>
```

-> `{success:true, sources:[{src,type,size}]}`. Ticket **dung 1 lan**; het han ->
`409 {"renewTicket":"..."}` -> doi ticket roi POST lai (retry 1 lan).

Module: `JavtifulTo.Playback(html)` (endpoint+ticket), `JavtifulTo.SourceUrls(json)` (lay `src`),
`JavtifulTo.RenewTicket(json)`; `Controller.ResolveLinksAsync` POST roi fallback 1 lan.
Khong co CSRF/token khac - chi can UA + Referer/Origin + `X-Requested-With`.

Do 2026-10-21: `/javtiful/vidosik` -> 200 `{"MP4": ...}`; `/javtiful/video?...&q=MP4` -> 302 proxy
-> 206 `video/mp4`, `ftypisom`.

## Relay bắt buộc lại (2026-11-28)

`javtiful.com` lại chặn TLS từ IP máy này (`SSL_connect closed` / `ECONNRESET`, curl_cffi + Node
+ .NET đều vậy) ⇒ `/javtiful` trả **503 `playlists`**. Nguyên nhân phụ: host **chưa nằm trong
ALLOW** của Worker `xn-relay` (deploy.py `BASE_ALLOW` + `src/index.js` + `wrangler.toml`) nên
request qua relay bị `403 host not allowed` — đúng nghi vấn "relay tự xoá site".

Đã làm:
1. `Tools/cf-relay`: thêm `javtiful.com` vào `BASE_ALLOW` (deploy.py), default trong `src/index.js`,
   `wrangler.toml` → `python3 deploy.py` (18 host, `check: OK`).
2. Module: `JavtifulTo.Relay(url)` wrap mọi URL host `javtiful.com` qua Worker, env
   `JAVTIFUL_RELAY` (fallback `XNHAU_RELAY`; rỗng = đi trực tiếp). Áp cho: GET list/detail,
   POST `/vn/video/{id}/playback` (ticket), và link stream trong `/javtiful/video`.

Đo sau fix: `/javtiful` **200 56.5KB 0.59s** (23 item) · pg2 200 · search 200 · sort 200 ·
`/vidosik` 200 `{qualitys:{MP4}, recomends:20}` 0.64s · stream **206 0.7s** ·
ffprobe qua `/proxy/`: **h264 1280x720 + aac**.
`play.sh` báo "KHÔNG RA STREAM" vì URL `/proxy/<hash>` **không đuôi** + 302 (bẫy đã biết),
không phải lỗi module.
