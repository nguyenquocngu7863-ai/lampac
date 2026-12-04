# Porno365 (`/porno365`)

Nguồn: `https://porno365x.blue` (redirect → `https://porno365x.art`) — tube (RU),
HTML server-side, card `li.video_block.trailer`. Module tự làm (nhóm A tĩnh), port từ
`Modules/NextHUB/sites/porno365.yaml` (yaml giữ lại, `enable:false`).

## Route

| route | ghi chú |
|---|---|
| `/porno365` | Mới nhất (`/1/`, page `/{N}/`) |
| `/porno365?sort=toprated` | `Đánh giá cao` (`/toprated/{N}/`) |
| `/porno365?sort=popular` | `Xem nhiều nhất` (`/popular/{N}/`) |
| `/porno365?c=<slug>` | thể loại (`/{cat}/1/`, page `/{cat}/{N}/`) |
| `/porno365?c=<slug>&sort=popular` | catsort → `/{cat}/popular/{N}/` |
| `/porno365?c=<slug>&sort=toprated` | catsort → `/{cat}/toprated/{N}/` |
| `/porno365?search=<q>` | `/search/?q={q}&page={N}` (q URL-encode, hỗ trợ Cyrillic) |
| `/porno365?rel=<uri>` | "Liên quan" — `total_pages: 1`, `pg>1` → rỗng |
| `/porno365/menu` | Tìm kiếm · Sắp xếp · Thể loại |
| `/porno365/genres?uri=` | Thể loại · Liên quan (cache 360 s) |
| `/porno365/vidosik?uri=` | `{qualitys, qualitys_proxy, recomends}`; `related=true` → list `tp=1` |

Menu **tiếng Việt**, 0 CJK/Cyrillic. `displayindex = 56`, `streamproxy = false`.
Chip thể loại trong popup được dịch sang tiếng Việt (map slug → nhãn qua `CatVi` +
`CatsFallback`), slug lạ thì bỏ gạch (Latin), không để chữ Nga. Models là tên người Nga
→ **bỏ khỏi popup** để tránh Cyrillic.

## URL thật (đo 2026-12-04)

| mục | URL |
|---|---|
| home / mới nhất | `/1/` ; `/{N}/` |
| top-rated | `/toprated/{N}/` |
| popular | `/popular/{N}/` |
| category | `/{cat}/1/` ; `/{cat}/{N}/` |
| catsort | `/{cat}/popular/{N}/` (most-popular), `/{cat}/toprated/{N}/` (top-rated) |
| search | `/search/?q={q}&page={N}` |
| detail | `/movie/<id>` (không slash cuối) |

- Card: `<li id="21590" class="video_block trailer">` → `<a class="image" href=".../movie/21590">`
  → `<div class="tumba"><img alt="TEN"></div><p>TEN</p></a>` + `span.duration` +
  `span.video_views` + `span.mini-rating`. **Site không in quality** → `quality = null`.
- Phân trang: `<div class="navigation"><a class="next_link" href="...">Показать еще</a>`.
  Site **không in** `paginator-last`. `Pages()` trả `pg+1` khi còn `<a class="next_link">`,
  ngược lại `pg`. Trang vượt cuối (home, category, sort, search) trả **200 với 0 card**
  (không 404).
- Detail: `h1[itemprop="name"]` (tên), `meta[property="video:duration"]` (giây),
  `span.duration` (hiển thị). `div.video-categories` có 2 block: `Категории` (link
  `/{slug}/`) và `Модели` (link `/models/{slug}/`). Không có pornstars/tags/studios khác.
- Related: `div.related > ul.video_list` (6 card `related_video trailer`), marker
  `Похожие видео` / `id="related_videos"`; sidebar top3days phải isolate.
- Stream (playerjs): `sources: [{file: "..._1080p.mp4?...",label:"1080p FullHD"}, ...]`
  gồm `240p/360p/480p/720p/1080p`. URL mp4 trực tiếp trên CDN `s4.cdnv365.com`,
  **200 `video/mp4` không cần Referer** → `streamproxy = false`. `auto` = bản cao nhất
  có mặt (1080p → 720p → …).

## Verify (2026-12-04)

home 48/tp=2 · pg2 48/tp=3 (0 trùng) · toprated 48/tp=2 · popular 48/tp=2 + pg2 ·
category aziatki 48/tp=2 + pg2 (0 trùng) · catsort aziatki+popular/toprated OK ·
search `русские` 48 + pg2 · search `milf` 48 · sort rác → home · slug rác → home ·
detail `/movie/21590` time `38:10` quality null · vidosik `240p..1080p,auto` (mp4) ·
genres 2 nhóm (Thể loại 3 / Liên quan 1) · rel 6/tp=1, pg2 rỗng · uri rác → 503 ·
menu 4 dòng / 0 CJK-Cyrillic · `popup.sh porno365` **PASS** · `play.sh` **PHÁT ĐƯỢC**
(h264, 307 MB) · `check.sh` 0 error.
