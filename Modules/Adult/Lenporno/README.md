# Lenporno (`/lenporno`)

Nguồn: `https://my.lenporno.xyz` — KVS tube (RU), HTML server-side, ~24 card/trang.
Module tự làm (nhóm A tĩnh), port từ `Modules/NextHUB/sites/lenporno.yaml`
(yaml giữ lại, `enable:false`).

## Route

| route | ghi chú |
|---|---|
| `/lenporno` | list `Mới nhất`, `?pg=N` |
| `/lenporno?sort=the-best\|most-popular` | sắp xếp toàn site (`Mới nhất` = mặc định) |
| `/lenporno?c=<slug>` | thể loại; thêm `&pg=N` |
| `/lenporno?search=<q>` | tìm kiếm, `&pg=N` |
| `/lenporno?rel=<uri>` | "Liên quan" — `total_pages: 1`, `pg>1` → rỗng |
| `/lenporno/menu` | Tìm kiếm · Sắp xếp (3) · Thể loại (động, **một** mục) |
| `/lenporno/genres?uri=` | Diễn viên · Thể loại · Liên quan (cache 360 s) |
| `/lenporno/vidosik?uri=` | `{qualitys, qualitys_proxy, recomends}`; `related=true` → list `tp=1` |

Menu **tiếng Việt**, 0 CJK/Cyrillic. Thể loại lấy từ danh sách tĩnh tiếng Việt (đúng slug);
tên diễn viên Nga trong popup được chuyển sang dạng slug Latinh (vd `jennifer-white` → `Jennifer White`).

## URL thật (đo 2026-12-04)

| mục | URL |
|---|---|
| latest | `/`, page N: `/new-update/{N}/` |
| sort | `/{sort}/{N}/` (vd `/the-best/1/`, `/most-popular/1/`) |
| category | `/<slug>/{N}/` (vd `/analnoye/1/`) |
| search | `/search/{q}/{N}/` (q nối `-`) |
| detail | `/video/<slug>` (href card là `www.lenporno.net/video/<slug>`, tải qua `my.` OK) |

- `Pages()` đọc khối `<div class="navigation">…</div>` → lấy số lớn nhất trong `>N</a>`.
- Site **không** hỗ trợ sort trong thể loại: `/analnoye/the-best/1/` và `/the-best/analnoye/1/`
  đều trả về trang chủ (`tp=1334`). Vì vậy khi đang ở thể loại, module bỏ dòng "Sắp xếp".

## Parse

- Card: `<div class="innercont">` → `<a class="preview_link" href=".../video/<slug>">`,
  `img[src]`, `div.duration` (vd `49:37`), `div.preview_title`.
  Site **không in quality chữ** trên card → `quality = null`; không có trailer mp4.
- Detail: `div.video_categories` có 2 khối `div.category_label`:
  `Категории:` (thể loại) + `Модели:` (diễn viên) → popup **Diễn viên + Thể loại**.
- Related sau marker `Похожее видео` (heading `div.relattitle`).

## Stream (đo 2026-12-04)

- `playerjs`: `file:"[240p] url,[360p] url,[480p] url,[720p] url,[1080p] url"`
  → `qualitys = {240p,360p,480p,720p,1080p,auto}` (`auto` = 1080p).
- Tải trực tiếp **200 video/mp4, không cần Referer** ⇒ `streamproxy=false`, không cần Chromium.
- `play.sh` decode h264 854x480 OK (5s đầu/cuối). CDN có thể hạ `file_fhd` → `file_hq` khi
  file gốc không có bản 1080p thật (hành vi CDN, không phải lỗi module).

## Verify (2026-12-04)

home 24/`tp=1334` · pg2 24/`tp=1334` · sort the-best 24/`tp=1071` · most-popular 24/`tp=1334` ·
cat analnoye 24/`tp=232` + pg2 24 · search milf 24/`tp=5` + pg2 24 · uri rác → home (không 500) ·
genres 3 nhóm (Diễn viên 3 · Thể loại 4 · Liên quan) · rel 6/`tp=1`, pg2 rỗng ·
menu 5 dòng / 63 thể loại / 0 CJK-Cyrillic · `popup.sh lenporno` **PASS** ·
`play.sh` **PHÁT ĐƯỢC** (h264 854x480, decode 5s đầu/cuối OK) · `check.sh` 0 error,
đã deploy + `nrestart`. `lenporno.yaml` → `enable:false`.
