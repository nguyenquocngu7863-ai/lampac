# Porno666

Tube Nga (KVS, HTML server-side, UTF-8). Port tay cho Lampac NextGen — nhánh "Site Nga mới",
không qua NextHUB (`sites/porno666.yaml` đã `enable: false`).

## Host

| | |
|---|---|
| Site | `https://wwwp.porno666.news` |
| Player/embed | `https://porno666.video/embed/<id>` |
| Stream CDN | `get_file` 302 → `mos2.porno666.video/remote_control.php` |

## URL

| loại | dạng |
|---|---|
| home / mới nhất | `/latest-updates/{pg}/` |
| hay nhất | `/top-rated/{pg}/` |
| phổ biến | `/most-popular/{pg}/` |
| thể loại | `/categories/<slug>/{pg}/` |
| tìm kiếm | `/search/<q>/` (**chỉ 1 trang** — `/2/` trả 404) |
| detail | `/video/<id>/` |

`Pages()` đọc nút "Последняя" (`class="last"` → `/<...>/509/`). Search không có pager →
`total_pages = 1`.

Thể loại **không có sort**: `/categories/<slug>/top-rated/1/` trả 404, nên dòng "Sắp xếp"
chỉ hiện ở top-level (home), không hiện khi đang ở category/search.

## Card

```html
<div class="item trailer">
  <a href="https://wwwp.porno666.news/video/17164/" title="TÊN">
    <div class="img"><img data-original=".../533x300/1.jpg" alt="TÊN">
    <div class="duration">39:14</div>
```

Site không in nhãn chất lượng trên card → `quality = null`. Item list có `json = true`
(thiếu cờ này thì plugin sisi play thẳng URL `/vidosik` như file media → "no supported source").

## Stream

1. `GET /video/<id>/` → iframe `https://porno666.video/embed/<id>`.
2. `GET` embed → flashvars:
   - `video_url` = 360p, `video_alt_url` (+ `video_alt_url_text`) = 720p.
3. `get_file` **302** sang `mos2.porno666.video/remote_control.php`, 206 `video/mp4`.

`streamproxy = true` — player Android không theo được redirect 302 (`no supported source`),
nên `qualitys` trả URL `/proxy/...`. Thứ tự key: `720p`, `360p`, `auto` (auto = 720p) —
`BaseSisiController.OrderedQualitys()` sắp cao→thấp khi serialize.

## Popup (long-press)

- **Thể loại**: các `<a href=".../categories/<slug>/">` sau nhãn `Категории:` — dịch slug →
  nhãn Việt bằng `CatsFallback` (42 mục, khớp menu); slug lạ fallback Title Case (Latin).
- **Liên quan**: `plain: true`, `?rel=<uri>` → block `id="list_videos_related_videos_items"`.

## Đo (2026-12-04)

| phép đo | kết quả |
|---|---|
| `/porno666` | 24 item · `tp=509` · 1.2 s |
| `?pg=2` | 24 item, khác trang 1 |
| `?sort=top-rated` / `most-popular` | 24 item, thứ tự khác |
| `?c=analnyy-seks` | 24 item · `tp=127` |
| `?search=milf` | 8 item · `tp=1` |
| `?search=<Cyrillic>` | chạy (q URL-encode) |
| `/vidosik` | `qualitys = 720p, 360p, auto` (đều `/proxy/`) · 9 recomends |
| `/genres` | 2 nhóm (Thể loại 5 chip · Liên quan 1) |
| `?rel=` | 9 item · `tp=1`; `rel&pg=2` rỗng |
| `popup.sh porno666` | **PASS** (2 nhóm / 6 chip) |
| `splay porno666` | **PLAYER DECODE DUOC** — `readyState=4`, `currentTime` chạy, `duration=2354`, `err=null` |
| `check.sh` | 0 error |

**User test app 2026-12-04: PHÁT ĐƯỢC ✅.**

`PLAYER DECODE DUOC` là mức agent tự đo (player web); "phát được" trên máy user vẫn cần user xác nhận.
