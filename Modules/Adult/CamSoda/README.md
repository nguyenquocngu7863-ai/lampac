# CamSoda (camsoda.com)

Module SISI. Host `https://www.camsoda.com`, `httpversion = 1` — **HTTP/2 bị Cloudflare chặn**
(đo: h2 + UA Chrome = 403; h1 + UA Chrome = 200).

## SORT / FILTER / PAGINATION (đo 2026-12-07)

**Sort** (path, không phải param):
- `/girls` (mặc định) · `/girls/new` · `/girls/top-rated`
- `?sort=`, `?order=`, `?page=` đều **bị bỏ qua** — đừng dùng.

**Filter** = panel Filters của `/girls` (`filter-module__sectionItem`), parser `CamSodaTo.Filters`
→ menu SISI dựng động, mỗi mục là `?path=<href>`:
- Top Rated (3) · Private Shows (6) · Ethnicity (6) · Body Type (3) · Age (6) · Hair (3) ·
  Tags (32) · Languages (15) · Region (6)
- href hợp lệ: `/girls…`, `/language/…`, `/region/…`, `/couples`, `/trans` (whitelist `SafePath`).

**Pagination**:
- List gốc: `?p=N` (KHÔNG phải `?page=`) — `/girls/milf?p=2` ra đúng trang khác.
- Trang tag/lọc: site **404** khi thêm `?p=2` → module trả 1 trang và `total_pages=1`
  (giới hạn của site, không phải bug).

## Popup

`/camsoda/genres?uri=<user>`:
- **Giới tính**: girls / couples / trans
- **Thẻ**: `userBio.tagListNew` (name + slug thật của phòng; trang runtime escape `\u0022`)
- **Liên quan**: "Phòng cùng thẻ" = `/camsoda?c=<slug đầu>`

## Stream

`/camsoda/vidosik?uri=<user>` → `qualitys` (`auto` + 720p/480p/240p/144p):
- Token + `stream_name` từ state của trang phòng; **edge riêng từng phòng** lấy từ
  `streamEdgeUrl` của list (`edge2-fld`, `edge3-ild`, `edge10-ild`…, KHÔNG hardcode).
  Hardcode `edge1-cod` làm nhiều phòng trả 500.
- Master: `https://<edge>/<stream_name>_v1/index.ll.m3u8?token=…` (LL-HLS, segment tải trực tiếp).

## Verify

`/camsoda` 98/trang, 11 trang · `?c=milf` 5 trang · `?path=/girls/asian` 13 ·
`?path=/language/russian` 48 · `popup` 23 thẻ + 2 nhóm · `splay camsoda` → PLAYER DECODE DUOC.

## Files

`ModInit.cs`, `Controller.cs`, `Service.cs`, `manifest.json`.
