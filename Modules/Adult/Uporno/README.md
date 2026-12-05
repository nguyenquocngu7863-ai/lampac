# Uporno

KVS tube (`www.uporno.xxx`), HTML server-side, UTF-8. Port tay cho Lampac NextGen —
không qua NextHUB (`sites/uporno.yaml` đã `enable: false`).

## Host

| | |
|---|---|
| Site | `https://www.uporno.xxx` |
| Ảnh | `/contents/videos_screenshots/...` (cùng host, `data-original`) |
| Stream | `/get_file/1/.../37816.mp4/?v-acctoken=...` → **302** `stor4.uporno.xxx/remote_control.php?file=...` |

## URL

| loại | dạng |
|---|---|
| home | `/latest-updates/{pg}/` |
| hay nhất | `/top-rated/{pg}/` |
| phổ biến | `/most-popular/{pg}/` |
| thể loại | `/categories/{cat}/{pg}/` |
| tìm kiếm | `/search/{q}/` · trang N: **AJAX** `search/?mode=async&function=get_block&block_id=list_videos_videos_list_search_result&q={q}&from_videos={N}` |
| detail | `/video/{id}/{slug}/` |

⚠️ Card href là link đổi hướng `/te3/o.php?l=video&u=<url thật>&pqr=...` → phải bóc tham số `u`
rồi lấy `/video/<id>/<slug>/`. Search friendly `/search/{q}/2/` trả **404** (vẫn có item) nên
trang 2+ phải gọi AJAX block.

Pagination của site chỉ in các trang gần (`href="#more"`, `data-parameters="from:N"`), **không có
last page** → module báo `total_pages = pg + 1` khi trang còn item (như Pornk/PerfektDamen).

## Card

```html
<div class="thumb thumb_rel item">
  <a href="/te3/o.php?l=video&u=https://www.uporno.xxx/video/37816/<slug>/?pqr=..." title="TÊN">
    <img data-original="..." data-preview="...">
    <div class="item-bottom"><div class="time">11:00</div></div>
  </div>
  <div class="title">TÊN</div>
```

## Stream

```js
video_url: 'https://www.uporno.xxx/get_file/1/.../37816.mp4/?v-acctoken=...'
```

- URL trả **302** sang `stor4.uporno.xxx/remote_control.php`.
- **Cả hop 1 và hop 2 đều đòi `Referer: https://www.uporno.xxx/`**; thiếu → 403.
- `/proxy` của Lampac mất header khi follow 302 (hop 2 → 403), nên module **resolve 302 sẵn**
  (`Range: bytes=0-0`, không follow) rồi trả URL CDN cuối; proxy chỉ fetch 1 lần kèm
  `headers_stream` (UA + Referer) → 206.
- `streamproxy = true`.

## Route

| route | việc |
|---|---|
| `GET /uporno?search=&c=&sort=&pg=` | list; `sort` ∈ `` (mới nhất) / `top-rated` / `most-popular` |
| `GET /uporno/vidosik?uri=/video/<id>/<slug>/` | `qualitys.auto` (URL CDN đã resolve) + `recomends` |
| `GET /uporno/genres?uri=...` | popup: Thể loại (15 chip tĩnh) + Liên quan |
| `GET /uporno?rel=<uri>` | list "Liên quan" (`pg>1` trả rỗng) |
| `GET /uporno/menu` | menu 3 mục: Tìm kiếm · Sắp xếp · Thể loại |

## Verify (2026-12-05)

- `check.sh` 0 error · deploy + `nrestart` · `loaded module: Uporno`
- home 20 · pg2 20 · `top-rated` 20 · `c=milf` 16, pg2 16 · `search=milf` 20, pg2 20
- `vidosik` qualitys `auto` (URL `/proxy/...` → 206 video/mp4 khi Range), `recomends` 16
- `genres` 2 nhóm / 15 chip · `?rel=` 16 item, `rel&pg=2` rỗng
- menu 0 CJK / 0 Cyrillic · `popup.sh uporno` **PASS**
- `splay uporno`: `rs=4`, `t=8.1s`, `d=660` → **PLAYER DECODE DUOC** (chưa phải user xác nhận)

Bug đã sửa: marker fetch sai (`item th` của site khác); `Dictionary[null]` không xảy ra ở đây
nhưng vẫn fallback key `auto`; `/proxy` + 302 + Referer → resolve 302 trong module.
