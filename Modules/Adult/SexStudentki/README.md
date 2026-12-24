# SexStudentki (`/sexstudentki`)

Nguồn: `https://x.sex-studentki.one` — tube (RU), HTML server-side, 24 card/trang.
Module tự làm, port từ `Modules/NextHUB/sites/sex-studentki.yaml`
(yaml giữ lại, `enable:false`).

## Route

| route | ghi chú |
|---|---|
| `/sexstudentki` | list `Mới nhất` = `/videos`, `?pg=N` → `?page=N` |
| `/sexstudentki?sort=popular\|trending\|feed` | sort **chỉ** ở list toàn cục (`/videos/popular`, `/videos/trending`, `/videos/feed`) |
| `/sexstudentki?c=<slug>` | thể loại (300 slug, có slug Cyrillic/dấu cách — `UrlEncode`); `&pg=N` → `?page=N`; **site không nhận sort ở category** (`?sort=` bị bỏ qua) ⇒ menu dòng `Sắp xếp` ẩn khi đang ở category |
| `/sexstudentki?rel=<uri>` | "Liên quan" (block `videos-page mini` trong detail) — `total_pages: 1`, `pg>1` → rỗng |
| `/sexstudentki/menu` | Sắp xếp (4, chỉ ở list toàn cục) · Thể loại (một submenu) |
| `/sexstudentki/genres?uri=` | Diễn viên · Thể loại · Liên quan (cache 360 s) |
| `/sexstudentki/vidosik?uri=` | `{qualitys, recomends}`; `related=true` → list `tp=1` |
| `/sexstudentki/video.mp4?uri=&q=` | resolve lại token mp4 rồi 302 → HostStreamProxy |

**Không có tìm kiếm**: `/search?q=` là CSR (`/sitemap/search.js` nội dung do client
dựng; server trả 0 item) ⇒ menu **không** có dòng `Tìm kiếm`.

## SORT / FILTER / PAGINATION (đo 2026-12-24)

| mục | URL | đo |
|---|---|---|
| latest | `/videos`, `/videos?page=N` | 24 item/trang, `?page=` (không phải `/page/N` — cái đó 404) |
| sort | `/videos/popular`, `/videos/trending`, `/videos/feed` | item đầu khác nhau so với latest; `?page=N` chạy |
| category | `/{slug}`, `/{slug}?page=N` | 24 item/trang; `?sort=` bị bỏ qua |
| catsort | — | site không có |
| pages | `div.pagination` chứa link `?page=N` (chỉ in ~7 link đầu) → lấy max | tp=7 trên `/videos` |
| detail | `/video/<slug-id>` | `<video id="player"><source src="https://studentki.cloud/v/12670.mp4?md5=..&expires=..">` |

## Parse

- Card: `class="video trailer"` với `<a href="/video/<slug>">`,
  `img class="image loading"` (`src` tương đối → thêm host), `div.title[title]`
  (fallback text), `icon-clock` → `span` duration `mm:ss`, `icon-eye` view (không dùng).
  Site **không in badge chất lượng** ⇒ `quality = null`.
- Card recomends trong detail: `class="video mini trailer"` → `Playlist` split
  theo `class="video "` để nhận cả hai dạng.
- Detail: `tags info-rows` (thẻ) → popup "Thể loại"; `tag-modifier` (model) → "Diễn viên";
  `videos-page mini` → recomends + `?rel=`.
- Taxonomy: 300 thể loại tiếng Nga → bảng dịch tiếng Việt tĩnh `CatsFallback` (301 mục,
  slug giữ nguyên dạng site: có cả slug Cyrillic như `азиатки и японки`, `пошлые разговоры`).
  **Menu tiếng Việt**, 0 ký tự CJK/Cyrillic/Thái/Hàn.

## Stream (đo 2026-12-24)

- `<source src="https://studentki.cloud/v/12670.mp4?md5=..&expires=..">` (expires ~3h),
  206 `video/mp4` khi có `Referer: https://x.sex-studentki.one/` ⇒ `streamproxy=true`.
- Token hết hạn ⇒ trả URL qua route `video.mp4` của module để resolve lại.
- `splay sexstudentki`: **rs=4, err=null, d=1567** (PLAYER DECODE DUOC).

## Ghi chú vận hành

- **Cache `hybridCache` (file-backed `cache/fdb`) không tự đổi theo source**: sửa bảng
  `CatsFallback` mà restart vẫn thấy menu cũ ⇒ phải xoá entry `sexstudentki:taxonomy`
  trong `~/lampac-run/cache/fdb` (gzip JSON) rồi `nrestart`.
- popup.sh sẽ FAIL "menu sai ngôn ngữ" nếu còn chip Cyrillic trong popup (do tag slug
  Cyrillic trên detail phải có trong `CatsFallback`; slug mới của site → thêm bản dịch).
