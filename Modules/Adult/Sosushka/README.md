# Sosushka — gi.sosushka.vip

Module SISI cho tube RU (KVS-style, HTML server-side), port từ `Modules/NextHUB/sites/sosushka.yaml` (yaml `enable: false`).

## URL thật (đo 2026-12-21)

| mục | URL |
|---|---|
| list mới nhất | `/new/` — trang N: `/new/page{N}/` (24 card/trang, `data-more-pages="598"`) |
| list phổ biến | `/top/all/month/` — trang N: `/top/all/month/page{N}/` (tp 598) |
| list hay nhất | `/bests/all/month/` — trang N: `/bests/all/month/page{N}/` (tp 252) |
| category | `/{slug}/` — trang N: `/{slug}/page{N}/`; sort: `/{slug}/popular/`, `/{slug}/rating/` (không có `bests`) |
| search | `/search/{q}/` (1 trang, 12 card, không phân trang) |
| detail | `/video/<slug>/` |

- **SORT** (đo: `/top/all/month/` vs `/bests/all/month/` vs `/new/` khác thứ tự; `/{c}/popular/` vs `/{c}/rating/` khác tập):
  - Home: `new` (mặc định), `top` = phổ biến, `best` = hay nhất.
  - Category: `new` mặc định, `top` → `/popular/`, `best` → `/rating/` (404).
- **Card**: `<div class="thumb">` → `<a href="https://gi.sosushka.vip/video/<slug>/">`, `<img data-src>` alt, `<span class="right"><i class="far fa-clock"></i> 30:57</span>`, badge `span.overlay.top-right` ("FULL HD"/"HD") → `quality`.
- **Phân trang**: `data-more-pages="N"` trong nút load-more (tổng số trang). Search không có (1 trang).
- **Taxonomy**: `/category/` **86 mục** (tên Nga) → bảng Việt hoá `CatsFallback` 86 mục (0 Cyrillic).
- **Popup detail**: khối `class="full-links"` 3 block: `fa-tag` → categories, `fa-user` → `/model/<slug>/`, `fa-hashtag` → `/tags/<slug>/`; chip model/tag URL `?c=model:<slug>` / `?c=tag:<slug>` (list `model`/`tags` page, `total_pages=1`). Related: khối `video-related` (bạn 35 item → popup `Liên quan`), `?rel=` 35 / tp 1.
- **Stream**: detail `<iframe id="frame-player" src="https://gi.sosushka.vip/embed/<id>/">` → embed có 4 `<source src=".../video_full_hd|video_hd|video_hq|video_lq/<slug>" type="video/mp4" size="1080|720|480|240">`.
  - `video_full_hd` **302 → `ftix.cdngu.top/...mp4`** (206, 1.85 GB). Module **resolve 302** (Range 0-0, `AllowAutoRedirect=false`) → URL CDN cuối, `streamproxy=true` → player nhận `/proxy/<hash>.mp4` (proxy trung gian 302 cũng làm Chrome báo `Format error`).
  - `qualitys = {1080p,720p,480p,240p,auto(=720p)}`.
- **Host chết/đổi**: `xxx.sosushka.me` → host hiện tại `gi.sosushka.vip`. `HostRx` chấp nhận `.sosushka.(vip|me|tv)`.

## Verify (2026-12-21)

- `check.sh` 0 error · `nreload Sosushka` 20–26 s · `/sisi` có `/sosushka` (idx 70), 0 trùng.
- home **24 / tp 598** · `?pg=2` 24 (0 trùng) · `?sort=top` 24 / tp 598 · `?sort=best` 24 / tp 252 · `?c=anal` 24 / tp 126 · `?c=anal&sort=best` 24 · `?search=milf` 12 / tp 1.
- card `quality=FULL HD`, `time=30:57`, `bookmark` đủ.
- `vidosik` `{1080p,720p,480p,240p,auto}` qua `/proxy/` · genres 3 nhóm (`Thể loại` 13, `Diễn viên` 2, `Liên quan` 1) · rel 35 / tp 1.
- menu 3 dòng / 88 subitem / **0 CJK-Cyrillic**.
- `splay sosushka` **PLAYER DECODE DUOC** (`rs=4`, `t=7.5s`, `d=1858`, `err=null`).
