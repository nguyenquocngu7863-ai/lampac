# Sexxxxhub

KVS tube (`sexxxxhub.com`), HTML server-side, UTF-8. Port tay cho Lampac NextGen —
không qua NextHUB (`sites/sexxxxhub.yaml` đã `enable: false`).

## Host

| | |
|---|---|
| Site | `https://sexxxxhub.com` |
| Ảnh | `/contents/videos_screenshots/...` (cùng host, `data-webp`) |
| Stream | `/get_file/1/<token>/<...>/<id>.mp4/?v-acctoken=...` → **302** `vcdn.coozeporn.com/...` |

## URL

| loại | dạng |
|---|---|
| home | `/latest-updates/{pg}/` |
| hay nhất | `/top-rated/{pg}/` |
| phổ biến | `/most-popular/{pg}/` |
| thể loại | `/categories/{cat}/1/` · trang N: **AJAX block** `?mode=async&function=get_block&block_id=list_videos_common_videos_list&sort_by=post_date&from={N}` |
| tìm kiếm | `/search/{q}/` · trang N: **AJAX** `search/?mode=async&function=get_block&block_id=list_videos_videos_list_search_result&q={q}&from_videos={N}` |
| detail | `/video/<slug>/` |

⚠️ Category và search **không có** URL friendly cho trang 2+ (`href="#videos"` + `data-parameters`),
phải gọi AJAX block. Response AJAX là fragment HTML, vẫn chứa `div.item.th` và pagination.

## Card

```html
<div class="item th">
  <a class="card" href="https://sexxxxhub.com/video/<slug>/" title="TÊN">
    <div class="media">
      <img data-webp="..." data-original="..." data-preview="...">
      <div class="sticky">20:52</div>
    </div>
    <div class="card-title">TÊN</div>
```

## Stream

```js
video_url: 'https://sexxxxhub.com/get_file/1/.../<id>.mp4/?v-acctoken=...'
```

Detail thường chỉ có 1 biến thể (không `video_url_text`, không `video_alt_url`) → qualitys `auto`.
URL trả **302** sang `vcdn.coozeporn.com` ⇒ bắt buộc `streamproxy = true`.

## Route

| route | việc |
|---|---|
| `GET /sexxxxhub?search=&c=&sort=&pg=` | list; `sort` ∈ `` (mới nhất) / `top-rated` / `most-popular` |
| `GET /sexxxxhub/vidosik?uri=/video/<slug>/` | `qualitys.auto` + `recomends` (Related Videos) |
| `GET /sexxxxhub/genres?uri=...` | popup: Thể loại (chip lấy động từ link `/categories/` của detail) + Liên quan |
| `GET /sexxxxhub?rel=<uri>` | list "Liên quan" (`pg>1` trả rỗng) |
| `GET /sexxxxhub/menu` | menu 3 mục: Tìm kiếm · Sắp xếp · Thể loại (30 tag, nhãn tiếng Việt) |

Popup chip dùng danh mục **động** (detail có tới 35 link category), không bị giới hạn ở 30 tag menu.
`CatTitle` tra bảng tĩnh, slug lạ thì Title-Case.

## Verify (2026-12-05)

- `check.sh` 0 error · deploy + `nrestart` · `loaded module: Sexxxxhub`
- home 30/`tp=331` · pg2 30 · `top-rated` 25/`tp=397` · `most-popular` 25/`tp=397`
- `c=pregnant` 25/`tp=3`, pg2 25 · `search=milf` 25/`tp=120`, pg2 25
- `vidosik` qualitys `auto` (URL `/proxy/...`), `recomends` 10
- `genres` 2 nhóm / 35 chip · `?rel=` 10 item, `rel&pg=2` rỗng
- menu 0 CJK / 0 Cyrillic · `popup.sh sexxxxhub` **PASS**
- `splay sexxxxhub`: `rs=4`, `t=6.0s`, `d=1252` → **PLAYER DECODE DUOC** (chưa phải user xác nhận)

Bug đã sửa: `qualitys[null]` (khi detail không có `video_url_text`) làm `Dictionary` ném lỗi → HTTP 500;
giờ fallback key `auto`.
