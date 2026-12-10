# BustyBus

Tube HTML server-side (không cần Chrome). Host: `https://bustybus.com`, alias SISI `bustybus`,
`displayindex = 205`.

## Route

| route | việc |
|---|---|
| `/bustybus` | list (home, sort, category, pornstar, channel, search) + menu |
| `/bustybus/vidosik?uri=` | quality MP4 ký hạn + recommends (lazy, không probe) |
| `/bustybus/genres?uri=` | popup long-press: nhóm "Thể loại" + "Liên quan" |
| `/bustybus?rel=<uri>` | list video liên quan (`total_pages: 1`, `pg=2` rỗng) |

`uri` = `/video?play=<id>` (id = `data-gallery-id` của card).

## SORT / FILTER / PAGINATION (đo 2026-12-10)

- **SORT** chỉ ở trang chủ, mỗi kiểu là **path riêng**: `/new-videos/{pg}/`,
  `/best-videos/{pg}/`, `/hot/{pg}/` (trang 1 của `hot` là `/`). `/random/` bỏ vì không phân trang.
- **FILTER**: thể loại `/videos/<slug>/{pg}/` (284 mục, lấy từ `/videos-by-categories/`),
  kênh `/channels/<slug>/{pg}/` (107 mục, lấy từ `/channels/`).
  (Diễn viên `/pornstar/<slug>/` bỏ 2026-12-10 theo yêu cầu — site có 500+ nên menu phải cắt
  bucket 2 tầng, dài dòng; đã xoá parser + nhánh `ps:` + mục menu.)
- **PAGINATION**: `.../<pg>/` (trang 1 không có số). Site **không in tổng số trang**, chỉ có nút
  `Next` (`li.b-pagination__next`) → `Pages()` trả `pg+1` khi còn Next, hết Next trả `pg`.
- **SEARCH**: `/search/<slug>/{pg}/`, slug lowercase nối bằng `-` (`big ass` → `/search/big-ass/`).

## Card

`name` ← `title` của `a.js-gallery-link` (fallback `div.b-thumb-item__title`) · `time` ←
`div.b-thumb-item__duration > span` · ảnh ← `img[data-src]` (bản jpg). Trang list 108 card.
Không bịa `quality` (site không in nhãn HD trên card).

Card "quảng cáo" (`div.b-thumb-item.random-thumb`) và template `{{ galleryId }}` bị bỏ vì
không có `href="/video?play=<số>"`.

## Stream

`<video id="video"><source src="https://vcdn02.bustybus.com/key%3D...%2Cend%3D<exp>/...mp4">`

- 1 nguồn duy nhất, là MP4 nhiều đoạn (`media=hls2/multi=240,480,720,1080,2160`) → trả key `Auto`.
- URL **ký hạn** (`data-url-exp`): phải fetch lại trang detail mỗi lần hết cache → cache vidosik
  chỉ **10 phút** (list cũng 10 phút).
- `streamproxy = true` + `Referer: https://bustybus.com/`.

## Menu

1. `Tìm kiếm`
2. `Sắp xếp: <đang mở>` — chỉ khi không search/không `c` (3 kiểu ở trên)
3. `Thể loại (284)`
4. `Kênh (107)`

Menu 100% tiếng Việt/Anh (tên riêng site giữ nguyên), 0 CJK/Cyrillic.

## Popup

Trang detail chỉ có khối `div.b-links-cloud--gallery` (5 thể loại của phim) → nhóm "Thể loại".
Diễn viên **không** phải thuộc tính phim trên trang detail (link `/pornstar/` chỉ nằm trong
tiêu đề card liên quan) → không bịa chip. `uri` rác/host lạ → `{"items":[],"groups":[]}` HTTP 200.

## Verify 2026-12-10

- `check.sh`: 0 error · `loaded module: BustyBus`
- home 108 item (`tp=2`) · `pg=2` 108 item khác trang 1 · `sort=new-videos` khác thứ tự home
- `c=cat:big-tits` 108 (`tp=2`) · `c=ch:brazzers` 108 (`tp=2`)
- `search=teen` 108 (`tp=2`) · `search=big ass` 108
- `vidosik`: 1 quality `Auto` + 54 recommends
- `genres`: 2 nhóm (Thể loại 5 chip + Liên quan) · `rel` 54 item `tp=1`
- `popup.sh bustybus` **PASS** · `splay bustybus` **PLAYER DECODE DUOC** (`rs=4`, `t=7.8`, `d=718`, `err=null`)

## Thay đổi 2026-12-10 (sau khi user test)

- Bỏ mục menu `Diễn viên` (kèm parser `Pornstars()`, nhánh `c=ps:`, helper `Buckets()`).
  Menu còn: Tìm kiếm · Sắp xếp · Thể loại (284) · Kênh (107). `check.sh` 0 error,
  home 108/tp=2, `popup.sh` vẫn PASS.
