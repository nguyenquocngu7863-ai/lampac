# Chaturbate (`/chu`)

Nguồn: `https://ru.chaturbate.com` — cam live (SSR + API room-list). Module gốc
upstream, đã nâng bộ lọc ngang Cam4 (2026-12-03). Site không có search dùng được
(nên không có chip Tìm kiếm).

## Route

| route | ghi chú |
|---|---|
| `/chu` | list live 90/trang; `?sort=f\|m\|c\|t`, `?r=NA\|SA\|AS\|ER\|O`, `?c=tag[,tag…]`, `?pg=N` |
| `/chu/menu` | menu 8 dòng: Giới tính · Vùng · 6 nhóm tag (không có Tìm kiếm) |
| `/chu/potok?baba=<username>` | `{qualitys}` — HLS master (`auto`), cần proxy/phiên đúng IP |
| `/chu/vidosik?uri=…` | **không có** — player route là `chu/potok` |

## API (đo 2026-12-03)

- `GET {host}/api/ts/roomlist/room-list/?enable_recommendations=false&limit=90`
  → JSON `{rooms:[…], total_count}`; `total_pages = ceil(total_count/90)`.
- `genders=f|m|c|t`; **bỏ param = tất cả** (8060 phòng). `sort=popular` và mọi
  `order_by`/`ordering` **không có tác dụng** (400 hoặc bị bỏ qua) ⇒ **không có dòng Sắp xếp**.
- `regions=` **chỉ nhận mã** `NA,SA,AS,ER,O` (`europe` → 400). Ghép được với tag/gender.
- `hashtags=<tag>` — 1 tag; nhiều tag **AND** bằng dấu phẩy (`milf,mature` = 216).
- Tag chết (0 kết quả): `korean`, `interactive`, `outdoor`, `shaven`, `muscular`,
  `gangbang` → đã bỏ khỏi menu, `ClampTags` whitelist nên gõ vào cũng tự rớt.
- `offset/limit` phân trang OK.

## Cấu hình

`SisiSettings`: `spider=false`, `httpversion=2`, `displayindex=62`,
`streamproxy=true`, `rchstreamproxy="web"`, `rhub=false` (code ép trong
`updateConf`; `init.conf` có thể bật lại), `rhub_fallback=true`,
`rhub_streamproxy=true`, `url_reserve=false`, `kit=false`.

Menu 6 nhóm tag: Dân tộc · Tóc · Dáng · Độ tuổi · Hành động · Tính năng.
Giữ tag của nhóm khác khi bấm chip mới (multi-tag AND), tối đa 5 tag.

## Verify (2026-12-03)

- home 91/`tp=91` · `sort=f` 91/`tp=66` · `sort=m` 91/`tp=14` · `sort=c` 91/`tp=4` ·
  `sort=t` 91/`tp=8` · sort lạ → tất cả
- `r=NA` 91/`tp=7` · `r=O` 90/`tp=5` · `r=XX` → tất cả · `sort=f&r=AS` 90/`tp=5`
- `c=milf` 90/`tp=7` · `c=milf,mature` 90/`tp=3` · `c=milf,mature&r=NA` 15/`tp=1` ·
  tag chết/junk → tất cả
- `pg=2`/`pg=3` 90 (khác trang 1) · `pg=2&c=milf` 90 · `/chu/menu` 8 dòng tiếng Việt 0 CJK
- `/chu/potok?baba=honeyyykate` 200 qualitys `[auto]`
- **User test trên Lampa: PHÁT ĐƯỢC** (token HLS trùng IP người dùng).
  `play.sh` trên URL `/proxy/...` báo `403 w3: session_duplicated` là
  **false-negative của script** (fetch qua proxy pool nên lệch phiên), không phải lỗi module.
- `check.sh` 0 error, đã deploy + `nrestart`.


## Chuẩn cam (2026-12-06)

- Card: `time = "LIVE"`, `model`, `bookmark(site=chaturbate)` → plugin SISI hiện
  "Thêm vào model yêu thích"; item vào row `/sisi/models`.
- Video URL: `chu/potok?uri=<user>&baba=<user>` (có `uri=` để plugin gọi popup).
- `/chu/genres?uri=<user>`: **Giới tính** (Tất cả/Nữ/Cặp đôi/Nam/Chuyển giới) +
  **Liên quan → "Phòng cùng thẻ"** = `/chu?tags=a,b,c` (hashtag thật của phòng).
  Hashtag lấy từ field `tags` của room-list JSON (cache theo username khi list nạp);
  fallback đọc og:description. Site **không có** tag/attribute phòng khác → không bịa.
- `?tags=` gửi **lặp param `hashtags=`** = OR (đo: OR 120 phòng, AND 1 phòng).

## Files

`ModInit.cs`, `Controller.cs`, `Service.cs`, `manifest.json`.
