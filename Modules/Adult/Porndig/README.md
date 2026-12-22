# Porndig — www.porndig.com

Module SISI cho tube EN/RU/DE, port từ `Modules/NextHUB/sites/porndig.yaml` (yaml `enable: false`).

## URL thật (đo 2026-12-21)

| mục | URL |
|---|---|
| list | `/video/page/{pg}` (36–60 card/trang; trang 1 `home` 60, page 2 36) |
| category | `/channels/{id}/{slug}/page/{pg}` (90 mục; `33/anal` 36/trang) |
| search | `/channels/33/{q}/page/{pg}` (nextHUB yaml; đo lại 200 — kết quả `milf` ra 36) |
| detail | `/videos/{id}/{slug}.html` |

- **SORT**: NextHUB yaml **không khai sort**. Nút "more videos" trên home có `data-force_url="/video?fltp=rating"` (cuối trang) — đo `fltp=rating` timeout/không ổn định (SSL flaky) ⇒ **module không thêm dòng "Sắp xếp"**.
- **Card**: `<section class="video_item_wrapper ..." data-post_id="260259" data-post_duration="600">` → `<h2 class="video_item_section_container"><a href="/videos/<id>/<slug>.html">TEN</a></h2>` → `<i class="icon icon_19 icon-ic_19_qlt_4k">` → `quality` ("4K"/"Full HD"/"HD"…), `<img src="https://image-cdn.porndig.com/.../320x180/clips/1.jpg">`, `<div class="bubble bubble_duration"><span>10:00</span></div>`.
- **Phân trang**: site không in tổng trang (load-more AJAX) — module trả `total_pages = pg+1` khi trang có card (SISI infinite scroll; trang vượt cuối 0 card → dừng).
- **Taxonomy**: `menu.categories` = 90 mục `{id}/{slug}` từ yaml NextHUB → bảng Việt hoá `CatsFallback` 90 mục (0 Cyrillic); menu `Thể loại: Tất cả` 1 submenu 90 mục.
- **Popup detail**: trang detail **không in link category/pornstar** — taxonomy nằm trong `<script type="application/ld+json">`: `keywords` (8 tag), `actor` (2 person), `productionCompany` (studio) → nhóm `Thẻ` 8 · `Diễn viên` 2 · `Hãng phim` 1 · `Liên quan` (`js_content_related_posts`, 35 card).
  - Chip tag/actor → `?search=<name>` (search site, 36 kết quả).
- **Stream**: detail `<link rel="prefetch" as="document" href="https://videos.porndig.com/player/index/...">` → player JSON `"src":[{master.mpd}, {multi-progressive codec=h264 srcSet[2160p…360p]}, {av1}]` → mp4 h264 **`video-cdn.porndig.com/...mp4?md5=...&expires=...`** (~3h, 206 trực tiếp).
  - `qualitys = {2160p,1080p,720p,540p,360p,auto(=1080p)}` · `streamproxy=false` (URL CDN trực tiếp, splay decode được).
- **SSL flaky**: `porndig.com` hay `SSL_connect: Connection closed abruptly` → `FetchRetry` thử 3 lần (cách 400 ms).

## Verify (2026-12-21)

- `check.sh` 0 error · `nreload Porndig` 25–31 s · `/sisi` có `/porndig` (idx 72), 0 trùng.
- home **36 / tp 2** · `?pg=2` 36 (0 trùng, tp 3) · `?c=33/anal` 36 · `?c=33/anal&pg=2` 36 · `?search=milf` 36 / tp 1.
- card `name/time=18:33/quality=Full HD`, `bookmark` đủ.
- `vidosik` `{2160p..360p,auto}` (5 quality) + 35 related · genres 4 nhóm (`Thẻ` 8, `Diễn viên` 2, `Hãng phim` 1, `Liên quan` 1).
- menu 1 dòng / 90 subitem / **0 CJK-Cyrillic**.
- `splay porndig` **PLAYER DECODE DUOC** (`rs=4`, `t=9.3s`, `d=1113`, `err=null`).
