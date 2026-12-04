# FamilyPorn (`/familyporn`)

Nguồn: `https://familyporn.tv` — KVS/Porntex tube (EN), HTML server-side, ~24 card/trang.
Module tự làm (nhóm A tĩnh), port từ `Modules/NextHUB/sites/familyporn.yaml` (yaml giữ lại, `enable:false`).

## Route

| route | ghi chú |
|---|---|
| `/familyporn` | list `latest`, `?pg=N`, `?list=latest\|top-rated\|most-popular` |
| `/familyporn?c=categories/<slug>` | thể loại (`?pg=N` → `?from=N`) |
| `/familyporn?c=tags/<slug>` | thẻ (`?pg=N` → path `/{N}/`) |
| `/familyporn?c=models/<slug>` | diễn viên/model (từ popup) |
| `/familyporn?search=<q>` | tìm kiếm (`?pg=N` → `?from_videos=N`) |
| `/familyporn?rel=<uri>` | "Liên quan" — `total_pages: 1`, `pg>1` → rỗng |
| `/familyporn/menu` | Tìm kiếm · Danh sách (3) · Thể loại (12) · Thẻ (595, **một** mục) |
| `/familyporn/genres?uri=` | Diễn viên · Thể loại · Thẻ · Liên quan (cache 360 s) |
| `/familyporn/vidosik?uri=` | `{qualitys, qualitys_proxy, recomends}`; `related=true` → list `tp=1` |

Menu **tiếng Việt**. Site **không có sort** cho category/tag/model → context đó chỉ dòng 1 +
taxonomy (không bịa dòng "Sắp xếp"). Listing (`latest-updates`/`top-rated`/`most-popular`) là
**chọn danh sách** (dòng "Danh sách"), không phải sort đổi thứ tự.

## URL thật (đo 2026-12-04)

| mục | URL |
|---|---|
| latest | `/latest-updates/`, page N `/latest-updates/{N}/` |
| top-rated | `/top-rated/`, page N `/top-rated/{N}/` |
| most-popular | `/most-popular/` (KHÔNG phải `/most-popular/{N}/` lỗi — path N vẫn 200), page N `/most-popular/{N}/` |
| category | `/categories/{slug}/`, page N `/categories/{slug}/?from={N}` (**không** dùng `/2/` → 404) |
| tag | `/tags/{slug}/`, page N `/tags/{slug}/{N}/` |
| model | `/models/{slug}/` (trang ít video, không phân trang) |
| search | `/search/{q}/`, page N `/search/{q}/?from_videos={N}` (không dùng `?from=` → bị bỏ qua) |

`/longest/` trả **404** → không có sort "Video dài" (yaml không khai báo, đã bỏ).

Pagination KVS khác nhau theo context: listing/tag/model dùng **path** `/{N}/`; category dùng
**query** `?from=N`; search dùng **query** `?from_videos=N`. `Pages()` đọc số trang từ khối
`.pagination` (`from*:N` / `class="num">N`), mặc định 1.

## Parse

- Card: `div.thumb-horizontal` → `a.link[href*=/videos/]`, `img[data-webp]` (fallback `src`),
  `div.description` title, `div.duration`, `data-preview` trailer.
- **Site không in quality dạng chữ** (chỉ duration + % rating) → `quality = null`.
- Thể loại động: `/categories/` `a.link[href=/categories/<slug>/][title]` (12 slug). Fallback 12.
- Thẻ động: `/tags/` `a[href=/tags/<slug>/]` (595 slug). Fallback vài thẻ phổ biến.
- Detail: model `a[href=/models/<slug>/]`; category trong `class="categories-wrap"` (slug có thể
  **rỗng** → slugify tên); tag trong `class="details-tags-wrap"` (bỏ dấu `,` cuối); related trong
  `id="list_videos_related_videos_items"`.

## Stream (đo 2026-12-04)

- Detail `kt_player` có `video_url: '...mp4'` (đôi khi thêm `video_alt_url`/`video_alt_url2`).
  Map `video_url=360p`, `video_alt_url=720p`, `video_alt_url2=1080p`, `auto` = cao nhất có.
- Tải trực tiếp **206 video/mp4**, **không cần Referer** (đo cả 2 kiểu URL: host
  `familyporn.tv/get_file/...` và CDN `nsnetworktour.newsensations.com`).
- `streamproxy = false`; `ResolveStreamAsync` không cần Chromium (HTTP thường đủ).
- Bỏ `/` sau `.mp4` (`...mp4/?token` → `...mp4?token`) để URL rõ đuôi `.mp4`; vẫn 206.
  Lưu ý: server có thể 302 sang `storus.familyporn.tv/remote_control.php?file=...mp4&acctoken=...`
  — body vẫn mp4, ffmpeg decode bình thường.

## Verify (2026-12-04)

home 24/`tp=10` · pg2 24/`tp=10` (0 trùng) · `list=top-rated` 24 · `list=most-popular` 24 ·
cat cousin 7/`tp=1` · cat virgin 24/`tp=4` · tag lesbian 24/`tp=4` · tag pg2 24/`tp=4` (0 trùng) ·
model anthony-pierce 12/`tp=1` · search milf 24/`tp=10` · search pg2 24/`tp=10` (khác trang 1) ·
genres 4 nhóm (Diễn viên 2 · Thể loại 1 · Thẻ 12 · Liên quan) · rel 12/`tp=1` · rel pg2 rỗng ·
uri rác → home (không 500) · menu 15 dòng / 12 thể loại / 595 thẻ / 0 CJK-Cyrillic ·
`popup.sh familyporn` **PASS** · `play.sh` 360p **PHÁT ĐƯỢC** (h264 640x360 + aac, decode 5s
đầu/cuối OK; cảnh báo đuôi URL do redirect `remote_control.php`, không phải lỗi stream) ·
`check.sh` 0 error.
