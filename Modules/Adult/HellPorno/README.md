# HellPorno (`/hellporno`)

Nguồn: `https://hellporno.com` — KVS tube (EN), HTML server-side, ~60 card/trang.
Module tự làm (nhóm A tĩnh), port từ `Modules/NextHUB/sites/hellporno.yaml`
(yaml giữ lại, `enable:false`).

## Route

| route | ghi chú |
|---|---|
| `/hellporno` | list `Mới nhất`, `?pg=N` |
| `/hellporno?c=<slug>` | thể loại; thêm `&pg=N` |
| `/hellporno?search=<q>` | tìm kiếm, `&pg=N` |
| `/hellporno?rel=<uri>` | "Liên quan" — `total_pages: 1`, `pg>1` → rỗng |
| `/hellporno/menu` | Tìm kiếm · Thể loại (động, chia lô 50) |
| `/hellporno/genres?uri=` | Diễn viên · Thể loại · Liên quan (cache 360 s) |
| `/hellporno/vidosik?uri=` | `{qualitys, qualitys_proxy, recomends}`; `related=true` → list `tp=1` |

Site **không có sort riêng** (chỉ "Mới nhất") → không dựng dòng "Sắp xếp"/"Danh sách".
Menu **tiếng Việt**, 0 CJK/Cyrillic.

## URL thật (đo 2026-12-04)

| mục | URL |
|---|---|
| latest | `/`, page N: `/{N}/` |
| category | `/<slug>/`, page N: `/<slug>/{N}/` (thể loại là path trực tiếp, KHÔNG `/categories/<slug>/`) |
| search | `/search/?q={q}`, page N: `/search/{N}/?q={q}` |
| detail | `/videos/<slug>/` |

- `Pages()` chỉ đọc đúng khối `div.pagination` (đến `</div>` đầu tiên) để không quét lố
  sang aside/category count. Đo: home `tp=4857`, cat anal `tp=579`, search milf `tp=994`.
- Taxonomy ở `/categories/` (104 slug động). Fallback 38 tĩnh.

## Parse

- Card: `<div class="video-thumb">` → `<a href=".../videos/<slug>/" class="title">TÊN</a>`,
  `img[src]`, `data-preview` (mp4 trailer trong `<video>`), `span.time` (vd `4:58`).
- **Site không in quality dạng chữ** (chỉ duration) → `quality = null`.
- Detail: `<h5>Categories</h5>` (link `/<slug>/`) + `meta og:video:actor` (Models)
  → popup **Diễn viên + Thể loại**. Related trong block "Related videos".

## Stream (đo 2026-12-04)

- Detail `kt_player` có 3 `<source … title="360p|720p|1080p" type="video/mp4">`
  → `qualitys = {360p, 720p, 1080p, auto}` (`auto` = cao nhất).
- Tải trực tiếp **206 video/mp4, không cần Referer** ⇒ `streamproxy=false`, không cần Chromium.
- `play.sh` chọn `auto` → redirect sang `*.ahcdn.com/.../hp-plug.mp4`, decode h264 1280x720 OK.

## Verify (2026-12-04)

home 60/`tp=4857` · pg2 60 (`tp=4857`, 3 card lặp do site tự lặp href) · cat anal 60/`tp=579`
+ pg2 60 (0 trùng) · search milf 60/`tp=994` + pg2 60 (1 card lặp do site) · uri rác → home
(không 500) · genres 3 nhóm (Diễn viên 1 · Thể loại 12 · Liên quan) · rel 24/`tp=1`, pg2 rỗng ·
menu 4 dòng / 104 thể loại / 0 CJK-Cyrillic · `popup.sh hellporno` **PASS** ·
`play.sh` **PHÁT ĐƯỢC** (h264 1280x720, decode 5s đầu/cuối OK) · `check.sh` 0 error.
