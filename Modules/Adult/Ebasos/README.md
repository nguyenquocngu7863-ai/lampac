# Ebasos — wel.ebasos.club

Module SISI cho tube RU (KVS/Porntex theme), port từ `Modules/NextHUB/sites/ebasos.yaml` (yaml `enable: false`).

## URL thật (đo 2026-12-21)

| mục | URL |
|---|---|
| list mới nhất | `/latest-updates/{pg}/` (36 card/trang, trang cuối `787`) |
| list hay nhất | `/top-rated/{pg}/` |
| category | `/categories/{slug}/{pg}/` (21 mục; `anal` 127 trang); sort: `/categories/{slug}/top/{pg}/` |
| search | `/search/{q}/{pg}/` (site top-level search trả về 0 item + block recommended 12 item; module lọc đúng container nên trả rỗng) |
| detail | `/videos/{id}/{slug}/` |

- **SORT** (đo: `/top-rated/1/` khác thứ tự + khác tập `/latest-updates/1/`; `/categories/anal/top/1/` khác `/categories/anal/1/`):
  - Home: `""` = mới nhất `/latest-updates/{pg}/`, `top-rated` = `/top-rated/{pg}/`.
  - Category: `""` = `/categories/{c}/{pg}/`, `top-rated` = `/categories/{c}/top/{pg}/`.
- **Card**: `<div id="list_videos_common_videos_list_items">` → `<div class="item ">` → `<a href=".../videos/<id>/<slug>/">`, `<img class="thumb" data-original>`, `<div class="duration">25:38</div>`, `<span class="title">`.
  - Site **không in badge chất lượng** trên card → `quality=null`.
- **Phân trang**: `<li class="last"><a href=".../787/">787</a></li>` trong `#list_videos_common_videos_list_pagination`. Trang vượt cuối 200 0 card.
- **Search**: container `list_videos_videos_list_search_result_items` (search site trả 0 item) + block `list_videos_recommended_videos_items` 12 item (module cắt container trước khi parse nên không lẫn recommended; `search` trả 200 rỗng, tp 1).
- **Taxonomy**: `/categories/` không có trang index riêng — liệt kê trong `/tags/` (21 mục: hd, aziatki, anal, ...). Bảng Việt hoá `CatsFallback` 21 mục (0 Cyrillic).
- **Popup detail**: block `Категории:` (`/categories/<slug>/` class `epucl` — site không in `<a>` cho model/tag trên detail, chỉ link `Модели:` text) → nhóm `Thể loại` (tên Nga → `CatTitle`); related `id="list_videos_related_videos_items"` (18 card) → `Liên quan`.
- **Stream**: detail iframe `https://www.slavnoe.net/embed/<id>/` → embed `flashvars` `video_url` (480p) + `video_alt_url` (720p), `get_file` **302 → `vid*.prscdn.work/remote_control.php?...mp4`** (206, cần cookie phiên embed — bindingToIP) → `streamproxy=true` → `/proxy/<hash>.mp4`.
  - `qualitys = {480p,720p,auto(=720p)}`.

## Verify (2026-12-21)

- `check.sh` 0 error · `nreload Ebasos` 27 s · `/sisi` có `/ebasos` (idx 71), 0 trùng.
- home **36 / tp 787** · `?pg=2` 36 (0 trùng) · `?sort=top-rated` 36 / tp 787 · `?c=anal` 36 / tp 127 · `?c=anal&sort=top-rated` 36 · `?search=milf` 0 item / tp 1 (site search rỗng).
- card `time=35:05`, `quality=null`, `bookmark` đủ.
- `vidosik` `{480p,720p,auto}` qua `/proxy/` · genres 2 nhóm (`Thể loại` 4, `Liên quan` 1) · rel 18 / tp 1.
- menu 3 dòng / 22 subitem / **0 CJK-Cyrillic**.
- `splay ebasos` **PLAYER DECODE DUOC** (`rs=4`, `t=6.2s`, `d=2105`, `err=null`).
