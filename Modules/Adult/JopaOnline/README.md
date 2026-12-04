# Jopa Online (`/jopaonline`)

Nguồn: `https://jopaonline.mobi` — KVS tube (RU), HTML server-side, ~24 card/trang.
Module tự làm (nhóm A tĩnh), port từ `Modules/NextHUB/sites/jopaonline.yaml`
(yaml giữ lại, `enable:false`).

## Route

| route | ghi chú |
|---|---|
| `/jopaonline` | list `Mới nhất`, `?pg=N` |
| `/jopaonline?sort=toprated\|popular` | sắp xếp toàn site (`Mới nhất` = mặc định) |
| `/jopaonline?c=<slug>` | thể loại; thêm `&sort=toprated\|popular`, `&pg=N` |
| `/jopaonline?search=<q>` | tìm kiếm, `&pg=N` |
| `/jopaonline?rel=<uri>` | "Liên quan" — `total_pages: 1`, `pg>1` → rỗng |
| `/jopaonline/menu` | Tìm kiếm · Sắp xếp (3) · Thể loại (động, **một** mục 31) |
| `/jopaonline/genres?uri=` | Diễn viên · Thể loại · Liên quan (cache 360 s) |
| `/jopaonline/vidosik?uri=` | `{qualitys, qualitys_proxy, recomends}`; `related=true` → list `tp=1` |

Menu **tiếng Việt**, 0 CJK/Cyrillic. Thể loại lấy từ danh sách tĩnh tiếng Việt (đúng slug);
tên diễn viên Nga trong popup được chuyển sang dạng slug Latinh (vd `emma-rosie` → `Emma Rosie`).

## URL thật (đo 2026-12-04)

| mục | URL |
|---|---|
| latest | `/`, page N: `/{N}` (KHÔNG slash cuối) |
| sort | `/{sort}/`, page N: `/{sort}/{N}` |
| category | `/categories/<slug>`, page N: `/categories/<slug>/{N}` |
| category + sort | `/categories/<slug>/{sort}`, page N: `/categories/<slug>/{sort}/{N}` |
| search | `/search/{q}`, page N: `/search/{q}/{N}` (q nối bằng `-`) |
| detail | `/porno-video/<id>` |

- Site chỉ cho **1 trang search tiếng Anh** (vd `milf` → 1 kết quả) nhưng search tiếng Nga
  phân trang đầy đủ (vd `трахает` → `tp=63`). Đây là hành vi của site, không phải lỗi module.
- `Pages()` đọc đúng khối `<ul class="pagination">…</ul>`.

## Parse

- Card: `<div class="th">` → `<a href=".../porno-video/<id>" title="TÊN">`,
  `img[src]`, `data-preview` (mp4 trailer), `div.th-duration` (vd `40:44`),
  `p.th-description` (tên).
- **Site không in quality dạng chữ** trên card → `quality = null`.
- Detail: `a[href=/categories/<slug>]` (thể loại) + `a[href=/models/<slug>]` (diễn viên)
  → popup **Diễn viên + Thể loại**. Related sau marker `Рекомендуем`.

## Stream (đo 2026-12-04)

- `playerjs`: `file:'[360p]url,[720p]url,[480p]url,[240p]url'`
  → `qualitys` sắp **720p → 480p → 360p → 240p → auto** (`auto` = 720p), thứ tự cao → thấp
  để Lampa lấy key đầu làm mặc định = **720p** (trước đây 360p đứng đầu → mặc định 360p).
- Tải trực tiếp **200 video/mp4, không cần Referer** ⇒ `streamproxy=false`, không cần Chromium.
- `play.sh` decode h264 1280x720 OK (5s đầu/cuối).

## Verify (2026-12-04)

home 24/`tp=577` · pg2 24/`tp=577` (0 trùng) · sort toprated/popular 24/`tp=577`
(19 trùng giữa 2 thứ tự, đúng là cùng tập đổi thứ tự) · cat anal 24/`tp=163` + pg2 23
(1 card lặp do site) · cat anal + toprated 23/`tp=163` + pg2 23 · search `трахает` 24/`tp=63`
+ pg2 24 (0 trùng) · uri rác → home (không 500) · genres 3 nhóm (Diễn viên 1 · Thể loại 5 ·
Liên quan) · rel 16/`tp=1`, pg2 rỗng · menu 3 dòng / **1** mục Thể loại (31) / 0 CJK-Cyrillic ·
`popup.sh jopaonline` **PASS** · `play.sh` **PHÁT ĐƯỢC** (h264 1280x720, decode 5s đầu/cuối OK) ·
`check.sh` 0 error, đã deploy + `nrestart`. `jopaonline.yaml` → `enable:false`.
