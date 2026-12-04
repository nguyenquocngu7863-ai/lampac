# FPO (`/fpo`)

Nguồn: `https://www.fpo.xxx` — KVS/Porntex tube (EN), HTML server-side, ~20 card/trang.
Module tự làm (nhóm A tĩnh), port từ `Modules/NextHUB/sites/fpo.yaml` (yaml giữ lại, `enable:false`).

> ⚠️ **2026-12-04** — nguồn **không ổn định, tải chậm** (lúc nhanh lúc timeout 30–40 s), nhưng vẫn `enable: true`.
> `streamproxy = true` (bật 2026-12-04 để player mặc định 720p và CDN có Referer/Origin).

## Route

| route | ghi chú |
|---|---|
| `/fpo` | list `latest`, `?pg=N`, `?list=latest\|top-rated\|most-popular` |
| `/fpo?c=categories/<slug>` | thể loại (`?pg=N` → path `/{N}/`) |
| `/fpo?search=<q>` | tìm kiếm (`?pg=N` → `?from_videos=N`) |
| `/fpo?rel=<uri>` | "Liên quan" — `total_pages: 1`, `pg>1` → rỗng |
| `/fpo/menu` | Tìm kiếm · Danh sách (3) · Thể loại (280, **một** mục) |
| `/fpo/genres?uri=` | Liên quan (detail không in thể loại/tag/model) (cache 360 s) |
| `/fpo/vidosik?uri=` | `{qualitys, qualitys_proxy, recomends}`; `related=true` → list `tp=1` |

Menu **tiếng Việt**. Site **không có sort** cho category → context đó chỉ dòng 1 + taxonomy.
Listing (`new-1`/`top-2`/`popular-2`) là **chọn danh sách** (dòng "Danh sách"), không phải sort.
FPO **không có** `/tags/` (404) và detail không in tag → menu/‌popup không có nhóm Thẻ.

## URL thật (đo 2026-12-04)

| mục | URL |
|---|---|
| latest | `/new-1/`, page N `/new-1/{N}/` |
| top-rated | `/top-2/`, page N `/top-2/{N}/` |
| most-popular | `/popular-2/`, page N `/popular-2/{N}/` |
| category | `/categories/{slug}/`, page N `/categories/{slug}/{N}/` |
| search | `/search/{q}/`, page N `/search/{q}/?from_videos={N}` |
| detail | `/video/{id}/{slug}/` |
| categories | `/categories/` (280 slug) |

- Search page ≥2: path `/search/{q}/2/` **404**, `?from=2` bị bỏ qua → phải dùng `?from_videos=N`.
- Category dùng **path** `/{N}/` (khác familyporn). `?from=N` cho kết quả tương đương.
- Homepage `/` là block "most recent" riêng (tp 539); module dùng `/new-1/` (tp ~20777) theo yaml.

## Parse

- Card: `<div class="item  ">` (2 dấu cách) → `<a href="/video/<id>/<slug>/" title="TÊN">`,
  `<img class="thumb" data-original="...">`, `<span class="duration">`, `data-preview`.
- **Site không in quality dạng chữ** → `quality = null`.
- Thể loại động: `/categories/` `a.item[href=/categories/<slug>/][title]` (280 slug). Fallback 12.
- Detail: **không** có link thể loại/tag/model; chỉ có related `id="list_videos_related_videos_items"`.

## Stream (đo 2026-12-04)

- Detail `kt_player`: `video_url` → đo được **854x480 = 480p**, `video_alt_url` → **1280x720 = 720p**
  (có thể có `video_alt_url2`=1080p / `video_alt_url3`=2160p). `auto` = cao nhất có.
- **Thứ tự `qualitys` từ cao xuống thấp** (`2160p → 1080p → 720p → 480p`): Lampa lấy key đầu tiên
  làm mặc định, nên player giờ mở **720p** (trước đây 480p đứng đầu → mặc định 480p).
- `streamproxy = true` + `headers_stream` Referer/Origin: `get_file` 302 sang
  `videosNN.fpo.xxx/remote_control.php`, CDN cần Referer trang site; player Android không tự gắn
  header → proxy để Lampac fetch/serve. Verify proxy: 302 → 206 `video/mp4`, ffprobe 720p
  `h264 1280x720`, 480p `h264 854x480`.
- **HTTP-only, KHÔNG còn fallback Chromium** (2026-12-04): site nhanh với DNS 1.1.1.1; nhánh
  Playwright headful cũ dựng nguyên bộ Chrome ~600MB mỗi lần parse fail và giữ pool → Termux
  hết RAM/swap, máy đơ. `Fetch<T>()` giờ chỉ `httpHydra.GetSpan`.
- Bỏ `/` sau `.mp4` (`...mp4/?token` → `...mp4?token`) cho rõ đuôi; vẫn 206.

## Lưu ý

Category pagination của site có **trùng lặp giữa trang 1/2** (đo: blowjobs 11/20, big-tits 5/20) —
đây là hành vi của site (thứ tự không ổn định), không phải lỗi parser. Home/pg2, listing/pg2 và
search/pg2 đều **0 trùng**.

## Verify (2026-12-04)

home 20/`tp=20777` · pg2 20 (0 trùng) · `list=top-rated` 20 · `list=most-popular` 20 ·
cat blowjobs 20/`tp=2295` · cat pg2 20/`tp=2296` · search milf 24/`tp=2440` · search pg2 24
(khác trang 1) · genres 1 nhóm (Liên quan) · rel 12/`tp=1` · rel pg2 rỗng · uri rác → home
(không 500) · menu 3 dòng / **1** mục Thể loại (280) / 0 CJK-Cyrillic · qualitys `720p,480p,auto`
(720p mặc định; proxy 206, ffprobe 1280x720 + 854x480) · `popup.sh fpo` **PASS** ·
`play.sh` 720p **PHÁT ĐƯỢC** (h264 1280x720 + aac, decode 5s đầu/cuối OK) ·
`check.sh` 0 error.
