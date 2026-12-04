# GayPornTube (`/gayporntube`)

Nguồn: `https://www.gayporntube.com` — KVS tube (EN), HTML server-side, ~41 card/trang.
Module tự làm (nhóm A tĩnh), port từ `Modules/NextHUB/sites/gayporntube.yaml`
(yaml giữ lại, `enable:false`).

> ⛔ **ĐÃ TẮT (2026-12-04)** — theo yêu cầu user: **không bật nội dung LGBT**. Giữ code làm
> tham chiếu, `manifest.json` để `enable: false` nên không còn xuất hiện trong `/sisi`.

## Route

| route | ghi chú |
|---|---|
| `/gayporntube` | list `latest`, `?pg=N` |
| `/gayporntube?list=latest\|random\|top-rated\|top-favorites\|most-viewed\|most-discussed\|longest` | chọn danh sách (dòng "Danh sách") |
| `/gayporntube?c=channels/<id>/<slug>` | thể loại (`?pg=N`) |
| `/gayporntube?search=<q>` | tìm kiếm (site chỉ 1 trang, không phân trang) |
| `/gayporntube?rel=<uri>` | "Liên quan" — `total_pages: 1`, `pg>1` → rỗng |
| `/gayporntube/menu` | Tìm kiếm · Danh sách (7) · Thể loại (37, **một** mục) |
| `/gayporntube/genres?uri=` | Thẻ · Liên quan (cache 360 s) |
| `/gayporntube/vidosik?uri=` | `{qualitys, qualitys_proxy, recomends}`; `related=true` → list `tp=1` |

Menu **tiếng Việt**. Site **không có sort riêng** cho category → context đó chỉ dòng 1 +
taxonomy (không bịa dòng "Sắp xếp"). Các mục `random`/`top-rated`/... là **chọn danh sách**
(dòng "Danh sách"), không phải sort đổi thứ tự.

## URL thật (đo 2026-12-04)

| mục | URL |
|---|---|
| latest | `/` page1, page N `/page{N}.html` |
| sort | `/most-recent/page{N}.html` (≡ `/page{N}.html`), `/random/page{N}.html`, `/top-rated/page{N}.html`, `/top-favorites/page{N}.html`, `/most-viewed/page{N}.html`, `/most-discussed/page{N}.html`, `/longest/page{N}.html` |
| category | `/channels/<id>/<slug>/`, page N `/channels/<id>/<slug>/page{N}.html` |
| search | `/search/videos/<q>/` (chỉ 1 trang; `page2.html` → 404) |
| detail | `/video/<id>/<slug>` **KHÔNG có dấu `/` cuối** (thêm `/` → 404) |

- Taxonomy ở `/channels/` (không phải `/categories/` — `/categories/` trả 404).
- Trang phân trang in `page{N}.html` + `class="last"` → `Pages()` lấy số trang lớn nhất.

## Parse

- Card: `<div class="item item-col" data-video-id="ID">` → `<a class="image…" href=".../video/...">`,
  `<img data-src>` (fallback `data-webp`/`src`), `data-preview`, `div.duration inline-duration`,
  tiêu đề ở `<a class="title">TÊN</a>` (fallback attr `title`).
- **Site không in quality dạng chữ** (chỉ duration) → `quality = null`.
- Thể loại động: `/channels/` `a[href=…/channels/<id>/<slug>/page1.html][title]` (37 slug).
  Fallback 17 tĩnh.
- Detail: chỉ in **Tags** (link `/search/videos/<tag>/`), không in model/category → popup chỉ có
  nhóm **Thẻ** + **Liên quan**. Related trong `id="custom_list_videos_related_videos_items"`.

## Stream (đo 2026-12-04)

- Detail `kt_player` chỉ có **1** `<source src="…/get_file/…/<id>.mp4/?v-acctoken=…" type="video/mp4">`
  → `qualitys = {auto}`.
- Tải trực tiếp **206 video/mp4, không cần Referer** ⇒ `streamproxy=false`, không cần Chromium.
- Chuẩn hoá `.mp4/?` → `.mp4?` cho rõ đuôi `.mp4` (vẫn 206; server có thể 302 sang
  `media-N-videos.gayporntube.com/remote_control.php?file=...mp4&acctoken=...`, body vẫn mp4).

## Verify (2026-12-04)

home 39/`tp=22294` · pg2 39 (0 trùng) · `list=top-rated` 41/`tp=21206` + pg2 41 (0 trùng) ·
`list=random|top-favorites|most-viewed|most-discussed|longest` mỗi 41 · cat
`channels/4/action` 41/`tp=8116` + pg2 41 (0 trùng) · cat `channels/35/big-cocks` 41/`tp=5075`
+ pg2 41 (0 trùng) · cat `channels/19/web-cam` 41/`tp=2876` · search milf 18/`tp=1` ·
search twink 41/`tp=147` · search pg2 rỗng (site 1 trang) · genres 2 nhóm (Thẻ 3 · Liên quan) ·
rel 20/`tp=1`, pg2 rỗng · uri rác → home (không 500) · menu 4 dòng / 37 thể loại / 0 CJK-Cyrillic ·
`popup.sh gayporntube` PASS · `play.sh` **PHÁT ĐƯỢC** (h264 268x480 + aac, decode 5s đầu/cuối OK;
cảnh báo đuôi URL do redirect `remote_control.php`, không phải lỗi stream) · `check.sh` 0 error.
