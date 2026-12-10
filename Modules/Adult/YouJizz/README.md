# YouJizz

> **ĐÃ TẮT 2026-12-10** — `manifest.json` đặt `"enable": false` (repo + runtime) vì
> www.youjizz.com chặn/tarpit IP máy (TCP+TLS OK nhưng server không trả HTTP). Bật lại:
> đổi `enable` → `true` rồi `lampac nrestart`. Code giữ nguyên, không xoá.

Tube HTML server-side (không cần Chrome). Host: `https://www.youjizz.com`, alias SISI `youjizz`,
`displayindex = 200`.

## Route

| route | việc |
|---|---|
| `/youjizz` | list (home, sort, category, tag, search) + menu |
| `/youjizz/vidosik?uri=` | danh sách quality + recommends (lazy, không probe) |
| `/youjizz/genres?uri=` | popup long-press: nhóm "Thẻ" + "Liên quan" |
| `/youjizz?rel=<uri>` | list video liên quan (`total_pages: 1`, `pg=2` rỗng) |

`uri` = `/videos/<slug>-<id>.html`.

## SORT / FILTER / PAGINATION (đo 2026-12-10)

- **SORT** chỉ có ở trang chủ, mỗi kiểu là **path riêng** (không phải query):
  `/newest-clips/{pg}.html`, `/most-popular/`, `/top-rated-week/`, `/trending/`,
  `/top-rated/`, `/top-rated-month/`, `/highdefinition/`. Đo: `newest-clips` id đầu
  `130268851…`, `most-popular` id đầu `128787391…` → khác thứ tự thật.
  Category/tag/search **không có sort** (path dạng khác, không có tham số) → dòng 2 chỉ hiện ở home.
- **FILTER**: thể loại `/categories/<slug>-{pg}.html` (49 mục lấy từ footer nav trang chủ,
  `/categories` và `/categories/` đều 404), thẻ `/tags/<slug>-{pg}.html` (trang `/tags` liệt kê
  12.070 thẻ, một trang duy nhất). Tag có dấu cách dùng `%20` (`/tags/ai%20generated-2.html` = 200).
- **PAGINATION**: `{path}-{pg}.html`; tổng trang ở `<input id="totalPageNumber" value="N">`
  (home 193828, category japanese 6, search "milf" 417, tag "ai generated" 67, most-popular 2000).
- **SEARCH**: `/search/<kw>-{pg}.html` (`/search/milf-1.html`, `big tits` → `big%20tits` = 200).

## Card (3 trường chữ)

`name` ← `a.agego-content-title` · `time` ← `span.time` (mm:ss site in) ·
`quality` ← có `span.i-hd` thì `HD`, không có thì `null`. Ảnh `img[data-original]`,
preview `a.frame.video[data-clip]`. Không bịa nhãn.

## Stream

`var dataEncodings = [...]` trong trang detail:
- `.mp4` (`//cdne-mobile.youjizz.com/...`) → quality theo `name` (360p/1080p…)
- `.m3u8` với `name=Auto` (`//abre-videos.youjizz.com/...`) → key `Auto`

**Ưu tiên HLS (fix 2026-12-10):** CDN mp4 `cdne-mobile.youjizz.com` **treo** khi nhận
`Range: bytes=0-` (đúng kiểu request của `<video>` trong browser) hoặc không Range — trình
duyệt báo *"no supported source was found"*. Chỉ range đóng (`bytes=0-1023`) mới trả 206.
HLS (abre-videos) không bị lỗi này → `Qualities()` trả HLS làm nguồn chính (240p…720p + Auto),
chỉ fallback sang mp4 khi trang không có m3u8 nào.

`streamproxy = true` + header `Referer: https://www.youjizz.com/` (CDN mp4 trả full file 259MB
nếu không Range; HLS master 200). Test: `splay YouJizz` → `PLAYER DECODE DUOC`.

## Menu

1. `Tìm kiếm`
2. `Sắp xếp: <đang mở>` — chỉ khi không search/không `c` (7 kiểu ở trên)
3. `Thể loại` (49)
4. `Thẻ N-M` — 12.070 thẻ, cắt bucket ≤300/submenu (SISI chỉ hiện 1 tầng) → 41 mục

Menu 100% tiếng Việt/Anh, 0 CJK/Cyrillic (đo 2026-12-10).

## Popup

Trang detail chỉ có khối `.tag-list` (23 thẻ) → nhóm "Thẻ"; **không có** khối category
theo phim (footer chỉ là "Trending Categories" toàn site, không phải thuộc tính phim) nên
chỉ hiện Thẻ + Liên quan. `uri` rác/host lạ → `{"items":[],"groups":[]}` HTTP 200.

## NextHUB

Site trùng với `Modules/NextHUB/sites/youjizz.yaml` → đã đặt `enable: false` để không hiện 2 lần.

## Verify 2026-12-10

- `check.sh`: 0 error
- home 24 item (`tp=193828`) · pg2 24 item khác trang 1
- `c=categories/japanese` 24 (`tp=6`), pg2 24 · `c=tags/ai generated` 24 (`tp=67`)
- `search=milf` 24 (`tp=417`) · `sort=most-popular` 24 (`tp=2000`)
- `vidosik`: 3 quality (360p/1080p/Auto) + 11 recommends
- `genres`: 2 nhóm (Thẻ 23 chip + Liên quan) · `rel` 11 item `tp=1` · `rel&pg=2` rỗng
- `popup.sh YouJizz` PASS · `splay YouJizz` PLAYER DECODE DUOC
