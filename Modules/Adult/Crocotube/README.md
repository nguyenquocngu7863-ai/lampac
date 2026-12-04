# CrocoTube (`/crocotube`)

Nguồn: `https://crocotube.com` — KVS/Porntex tube (Nga/EN), HTML server-side, ~60 card/trang.
Module tự làm (nhóm A tĩnh), port từ `Modules/NextHUB/sites/crocotube.yaml` (yaml giữ lại, `enable:false`).

> ⛔ **ĐÃ TẮT (2026-12-04)** — user test app: site **phát hiện và chặn stream**, clip hiện
> cảnh báo "lên web chính thức xem"; site chỉ có clip ngắn, user không dùng. Giữ code làm
> tham chiếu, `manifest.json` để `enable: false` nên không còn xuất hiện trong `/sisi`.

## Route

| route | ghi chú |
|---|---|
| `/crocotube` | list `latest`, `?pg=N`, `?list=latest\|top-rated\|most-popular\|longest` |
| `/crocotube?c=categories/<slug>` | thể loại; thêm `&sort=top-rated\|most-popular\|longest` |
| `/crocotube?c=tags/<slug>` | thẻ |
| `/crocotube?c=pornstars/<slug>` | diễn viên (từ popup) |
| `/crocotube?search=<q>` | tìm kiếm (`?pg=N` được) |
| `/crocotube?rel=<uri>` | "Liên quan" — `total_pages: 1`, `pg>1` → rỗng |
| `/crocotube/menu` | Tìm kiếm · Danh sách (4) · Thể loại (động, **một** mục) · Thẻ |
| `/crocotube/genres?uri=` | Diễn viên · Thể loại · Liên quan (cache 360 s) |
| `/crocotube/vidosik?uri=` | `{qualitys, qualitys_proxy, headers_stream, recomends}`; `related=true` → list `tp=1` |

Menu **tiếng Việt**, site **không có sort kiểu `?sort=`** — 4 mục "Hay nhất/Phổ biến/Video dài"
là LISTING path riêng (`/top-rated/`, `/most-popular/`, `/longest/`). Trên trang thể loại/thẻ
cùng path đó được nối sau slug (`/categories/model/top-rated/`) nên hiển thị là "Sắp xếp".

## URL thật (đo 2026-12-04)

| mục | URL |
|---|---|
| latest | `/`, page N: `/{N}/` |
| top-rated | `/top-rated/`, page N: `/top-rated/{N}/` |
| most-popular | `/most-popular/`, page N: `/most-popular/{N}/` |
| longest | `/longest/`, page N: `/longest/{N}/` |
| category | `/categories/{slug}/`, page N: `/categories/{slug}/{N}/` |
| category + sort | `/categories/{slug}/{sort}/`, page N: `.../{sort}/{N}/` |
| tag | `/tags/{slug}/`, page N: `/tags/{slug}/{N}/` |
| pornstar | `/pornstars/{slug}/`, page N: `/pornstars/{slug}/{N}/` |
| search | `/search/?q={q}`, page N: `/search/{N}/?q={q}` |

yaml ghi `search/{page}/?q=` — đúng cho page ≥2; page 1 phải là `/search/?q=` (không có `/1/`).

## Parse

- Card: `div.thumb` → `a[href="/videos/<slug>/"]`, `img[src]`, title `div.ct-video-thumb-title`,
  duration `div.ct-video-thumb-duration`, trailer `a[data-preview]`.
- **Site không in quality dạng chữ** (chỉ có icon `ct-video-thumb-hd-icon`) → `quality = null`
  (không bịa). `time` lấy từ duration.
- Thể loại: `/categories/` → `a.ct-az-list-item[href="/categories/<slug>/"]` (533 slug, A–Z).
  Fallback bảng tĩnh 26 mục.
- Thẻ: nav homepage → `a[href="/tags/<slug>/"]` (4: bisexual/gay/lesbian/shemale). Fallback tĩnh.
- Liên quan: khối sau `div.ct-related-videos-title` (cùng card parser).

## Stream (đo 2026-12-04)

- Detail có `<source src="https://crocotube.com/get_file/1/<hash>/<id>/<id>_{360,720,1080}p.mp4/?v-acctoken=...">`
  → mp4 trực tiếp; regex `_(\d{3,4})p\.mp4` → quality `360p/720p/1080p` + `auto` (cao nhất).
- Tải trực tiếp **206 video/mp4**, **không cần Referer** (đo cả có/không Referer). Token
  `v-acctoken` lấy tươi mỗi lần fetch detail (cache 30 s) nên không hết hạn.
- `streamproxy = false`; `ResolveStreamAsync` không cần Chromium (HTTP thường đủ).

## Verify (2026-12-04)

home 60/`tp=2` · pg2 60/`tp=3` (khác trang 1) · `?list=top-rated` 60 · cat model 60 ·
`cat&sort=top-rated` 60 (khác thứ tự) · tag bisexual 60 · search milf 60/`tp=2` ·
search pg2 60/`tp=3` · pornstar nozomi-momoki 2/`tp=1` · genres 3 nhóm (Diễn viên 1 · Thể loại 12 ·
Liên quan 1) · rel 15/`tp=1` · rel pg2 rỗng · uri rác/host lạ → `{items:[],groups:[]}` (không 500) ·
`popup.sh crocotube` **PASS** · vidosik `qualitys=[360p,720p,1080p,auto]` ·
`ffprobe` 720p **h264 1280x720 + aac** (206 video/mp4) · menu 0 CJK/Cyrillic · `check.sh` 0 error.
