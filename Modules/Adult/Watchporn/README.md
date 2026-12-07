# Watchporn (watchporn.to)

Module SISI cho tube **KVS** `watchporn.to` (theme riêng "watchporn", HTML server-side, UTF-8).
Port từ `Modules/NextHUB/sites/watchporn.yaml` (yaml đã tắt sau khi module lên).

- Alias SISI: `watchporn` · route: `/watchporn`, `/watchporn/menu`, `/watchporn/vidosik`,
  `/watchporn/video`, `/watchporn/genres`
- displayindex: 86 · `streamproxy = false` (module tự proxy, xem mục Stream)
- Nguồn: `Service.cs` (parse) + `Controller.cs` (route/cache) + `ModInit.cs`

## Card / parser

```html
<div class="thumb item wp-card">
  <a class="wp-card__link" href="https://watchporn.to/video/<id>/<slug>/" title="Tên">
    <img data-webp="...jpg" data-preview="...preview.mp4/">
    <span class="wp-dur">11:26</span>
  </a>
  <div class="wp-cbody"><a class="wp-ctitle" ...>Tên</a> ...
```

- Split card: `class="thumb item` (thẻ chip taxonomy dùng `class="item thumb"` — thứ tự ngược nên không lẫn).
- name ← `title` của `a.wp-card__link` (fallback `a.wp-ctitle`) · time ← `span.wp-dur` ·
  picture ← `data-webp` (fallback `src`) · preview ← `data-preview`.
- Trang: parse `of 3,819` trong form `wp-pag__go` (fallback `data-total`). Trang studio **không** có
  `data-total` → bắt buộc đọc `of N`.

## SORT / FILTER / PAGINATION (đo 2026-12-07, curl_cffi chrome124)

| kiểu | URL | ghi chú |
|---|---|---|
| Mới nhất | `/latest-updates/{pg}/` | 39 card/trang · `tp=3819` |
| Hay nhất (sort) | `/top-rated/{pg}/` | 19 card/trang · `tp=7839` |
| Phổ biến (sort) | `/most-popular/{pg}/` | 19 card/trang |
| Thể loại | `/categories/{slug}/{pg}/` | 63 thể loại, lấy động từ `/categories/` · vd anal `tp=835` |
| Thể loại + sort | `/categories/{slug}/?sort_by=rating\|video_viewed&from={pg}` | `total` đổi (anal 835 → 840) và sequence đổi = sort thật |
| Hãng phim | `/sites/{slug}/{pg}/` | 25 studio đầu (trang 1 của `/sites/`, 52 trang) |
| Hãng phim + sort | `/sites/{slug}/?sort_by=rating\|video_viewed&from={pg}` | đo `lildsplayhouse`: sequence đổi |
| Diễn viên | `/models/{slug}/{pg}/` | mở từ chip popup (không đưa vào menu) |
| Thẻ | `/tags/{slug}/{pg}/` | mở từ chip popup · vd deepthroat `tp=2234` |
| Search | `/search/{q}/` · trang N: `/search/{q}/?from_videos={N}` | 39 card/trang · `milf tp=154` |
| Liên quan | khối `#list_videos_related_videos` của detail | 15 card, `?rel=` luôn `total_pages=1`, `pg>1` rỗng |

- **Dòng 2 menu** = "Sắp xếp: Mới nhất / Hay nhất / Phổ biến" (`sort=top|popular`, giữ `c=`/`s=`).
  Search **không** hiện dòng 2 vì chưa đo sort cho search (không bịa).
- Giới hạn đã đo: `/sites/milf/` = 404 (thể loại phải đi `/categories/`, studio đi `/sites/`);
  trang studio không có `data-total`; số card/trang lệch 39 (list/search) vs 19 (category/studio/sort).

## Menu

| dòng | nội dung |
|---|---|
| 1 | Tìm kiếm · Thể loại (63 chip, cache 6h) · Hãng phim (25 studio trang 1, cache 6h) |
| 2 | Sắp xếp: … (3 mục) |

- **Không port row "Pornstars" (`/models/`) và toàn bộ 52 trang `/sites/`** vào menu: thư mục >1000 mục,
  menu SISI không dùng được. Vẫn vào được bằng chip popup (diễn viên/hãng) — ghi ở đây theo luật
  "không bỏ row im lặng".

## Popup (`/watchporn/genres?uri=`)

5 nhóm: **Thể loại** (`a.wp-vchip` → `?c=`) · **Diễn viên** (`a.wp-cast` `wp-cast__n` → `?m=`) ·
**Hãng phim** (`wp-studio__lg` + `b` → `?s=`) · **Thẻ** (`a.wp-tag` → `?t=`) · **Liên quan** (`plain:true`).
`popup.sh watchporn` → PASS (4 nhóm/10 chip, rel 15 item).

## Stream (cookie-bound)

- Detail có `video_url: '..._720p.mp4/?v-acctoken=...'` + `video_alt_url: '..._1080p.mp4/...'`
  (nhãn ở `video_url_text` / `video_alt_url_text`).
- `/get_file/...` **chỉ trả 206 khi gửi cookie `kt_acctoken` (bind IP)** do trang detail set
  (thiếu cookie → 403 text/html; cookie giả → 403). Vì vậy `streamproxy=false` và module tự proxy
  qua `/watchporn/video?p=<b64 url>&q=<quality>&d=<b64 detail>`:
  `Service.Session` = HttpClient + CookieContainer dùng chung cho detail và stream; Range được
  chuyển tiếp; 403 → fetch lại detail (cookie mới) rồi resolve lại đúng `q`.
- Đo: `Range: bytes=0-4095` → 206 `video/mp4`, `bytes 0-4095/61074937`; `ffprobe` qua route:
  **h264 1280x720 + aac, 685s**.

## Verify 2026-12-07

| mục | kết quả |
|---|---|
| `/watchporn` | 39 item, `tp=3819`, 1.0s cold |
| `?pg=2` | 39 item, 0 trùng trang 1 |
| `?sort=top` / `?sort=popular` | 19 item, sequence khác hẳn |
| `?c=anal` | 19/`tp=835`; pg2 0 trùng; `?c=anal&sort=top` sequence đổi |
| `?s=blacked` | 19/`tp=24` · `?m=lil-d` 19/`tp=4` · `?t=deepthroat` 19/`tp=2234` |
| `?search=milf` | 39/`tp=154`, pg2 0 trùng |
| vidosik | `qualitys` 720p+1080p, `recomends` 15 |
| stream | 206 `video/mp4`, ffprobe h264 720p |
| `popup.sh` | **PASS** (4 nhóm/10 chip, rel 15) |
| `sisi-play.sh` | **PLAYER DECODE DUOC** (Chrome thật) |
| menu ngôn ngữ | 0 ký tự CJK/Cyrillic/Thái |
| SSRF | uri host lạ → `{items:[],groups:[]}`; `?rel=&pg=2` → list rỗng `tp=1` |
