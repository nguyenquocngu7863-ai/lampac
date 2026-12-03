# Analdin (`/analdin`)

Nguồn: `https://www.analdin.com` — KVS/Porntex tube (JAV/Âu), HTML server-side, 100 card/trang.
Module tự làm (nhóm B), port từ `Modules/NextHUB/sites/analdin.yaml` (yaml giữ lại, `enable:false`).

## Route

| route | ghi chú |
|---|---|
| `/analdin` | list `latest-updates`, `?pg=N`, `?c=<slug>`, `?search=<q>`, `?list=latest-updates\|top-rated\|most-popular` |
| `/analdin?rel=<uri>` | "Liên quan" — `total_pages: 1`, `pg>1` → rỗng |
| `/analdin/menu` | Tìm kiếm · Danh sách (3) · Thể loại (động, chia lô 25) |
| `/analdin/genres?uri=` | Thể loại · Diễn viên · Thẻ · Liên quan (cache 360 s) |
| `/analdin/vidosik?uri=` | `{qualitys, qualitys_proxy, headers_stream, recomends}`; `related=true` → list `tp=1` |

Menu **tiếng Việt**, site **không có sort** → không dựng dòng "Sắp xếp".

## Cloudflare / stream (đo 2026-12-03)

- Trang list/detail: `httpHydra` (.NET) bị CF trả trang rỗng ~5 KB / 0 card → fallback
  **Chromium headful** trên `DISPLAY=127.0.0.1:1` (`Chromium.HeadlessOverride=false`).
  HTML chuẩn là ~622 KB / 100 card. Site đổi title `<strong>` → `<strong class="title">`.
- `get_file/...?v-acctoken` bị **CF challenge với HttpClient .NET (403)**, nhưng chuỗi redirect
  `www.analdin.com/get_file` → `vcdn.analdin.com` → `ip*.ahcdn.com` và **host cuối `ahcdn.com`
  tải được bằng client thường** (206 video/mp4).
  → `RedirectAsync()` mở Chromium, `page.RouteAsync` cho qua hop `get_file`/`vcdn`, **abort tại
  `ahcdn.com` và chụp URL** (không tải file), trả link CDN trực tiếp. Cache `vidosik` 300 s.
- Không dùng relay/CF worker.

## Verify (2026-12-03)

home 100 · tp 2821 · pg2/3/4/5 khác trang · search 100/tp69 · cat anal 100/tp69 ·
list top-rated 100/tp2810 · genres 4 nhóm/38 chip · rel 10/tp1 · menu 8 dòng 0 CJK/Cyrillic ·
uri rác/host lạ → rỗng (không 500) · `popup.sh analdin` **PASS** ·
`play.sh /analdin/vidosik?...` → `ahcdn.com` **PHÁT ĐƯỢC** (h264 720p, 206, decode 5 s đầu+cuối).
