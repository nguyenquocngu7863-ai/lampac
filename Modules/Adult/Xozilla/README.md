# Xozilla

Tube HTML server-side (KVS, không cần Chrome). Host: `https://www.xozilla.com`,
alias SISI `xozilla`, `displayindex = 215`.

Bản NextHUB `Modules/NextHUB/sites/xozilla.yaml` đã **tắt** (`enable: false`) để SISI chỉ còn
một mục Xozilla (module này); runtime `~/lampac-run/module/NextHUB/sites/xozilla.yaml` phải
copy cùng nội dung khi deploy.

## Route

| route | việc |
|---|---|
| `/xozilla` | list (home, sort, category, search) + menu |
| `/xozilla/vidosik?uri=` | quality MP4 (acctoken hạn ngắn) + recommends |
| `/xozilla/genres?uri=` | popup long-press: nhóm "Thể loại" + "Liên quan" |
| `/xozilla?rel=<uri>` | list video liên quan (`total_pages: 1`) |

`uri` = `/videos/<id>/<slug>/` (lấy từ `bookmark.href` của card).

## URL / SORT / FILTER (đo 2026-12-11)

- **SORT**: `/latest-updates/<pg>/`, `/top-rated/<pg>/`, `/most-popular/<pg>/`.
- **CATEGORY**: `/categories/<slug>/<pg>/` — 269 mục lấy từ `/categories/`.
  Pager của category là AJAX (`data-parameters="...;from:02"`) → `Pages()` đọc thêm `from:(\d+)`.
- **SEARCH**: `/search/<slug>/`, **không phân trang** (100 item cố định).
  Nếu `/search/` rỗng thì thử thẳng `/categories/<slug>/`.
- **HOME**: 100 item/trang, pager `/latest-updates/<n>/` tới 2738.

## Card

`<a class="item" href=".../videos/<id>/<slug>/">` + `<strong class="title">`,
thumb `data-original="https://i.xozilla.com/.../300x169/4.jpg"`, `<div class="duration">5m:13s</div>`
(home đôi khi comment duration nhưng vẫn còn trong HTML).

## Stream (QUAN TRỌNG)

KVS flashvars: `video_url` (540p) + `video_alt_url` (720p) — cả hai là mp4 thật.

**Site chặn TLS client .NET**: `httpHydra` trả rỗng (500/503 dù URL đúng), trong khi
`curl_cffi impersonate=chrome124` trả 200 → module lấy HTML qua python subprocess
(`XozillaTo.CffiGet`, học từ Txxx).

**Referer là bẫy** (giống SunPorno): không Referer → 206; Referer `https://www.xozilla.com/`
→ 206; Referer `http://127.0.0.1:9118/` (player Chrome) → **403**. Vì vậy `vidosik` phải trả
qua `OnResult` (HostStreamProxy) và `headers_stream` **không** gửi Referer.

## Verify (2026-12-11)

- `/xozilla` 100 item tp 2738 · top-rated 99 · most-popular 99 · `c=cat:asian` 79 (tp 178) ·
  `search=asian` 99 · `pg=2` khác trang 1.
- `vidosik` → `{720p, 540p}` qua `/proxy/...`; `genres` 2 nhóm / 22 chip; `rel` 1 item.
- `popup.sh xozilla` **PASS**; `splay xozilla` **PLAYER DECODE DUOC** (readyState 4, time 8.4 s,
  duration 313 s) — CDN xozilla nhanh hơn SunPorno.
