# OMGJAV

Nguồn: `https://omgjav.com` (JAV, ~84k phim; Astro static, HTML server-side).
Porndude: mục "Asian Porn Sites", #61.

## Route

| Route | Ý nghĩa |
|---|---|
| `/omgjav` | Phổ biến (hottest) |
| `/omgjav?c=newest` | Mới nhất |
| `/omgjav?c=cat:<slug>` | Thể loại (`/categories/<slug>`) |
| `/omgjav?c=act:<slug>` | Diễn viên (`/actresses/<slug>`) |
| `/omgjav?c=std:maker/<slug>` | Hãng (nhóm `maker|label|director`) |
| `/omgjav?search=<q>` | Tìm kiếm (`/search?query=`) |
| `/omgjav?pg=N` | Trang N (xem mục phân trang) |
| `/omgjav?rel=<uri>` | Phim liên quan (khối Related trong trang detail) |
| `/omgjav/vidosik?uri=/v/<CODE>` | `qualitys` + `recomends` |
| `/omgjav/video.m3u8?uri=/v/<CODE>` | 302 → HLS qua proxy |
| `/omgjav/genres?uri=/v/<CODE>` | Popup long-press (thể loại / diễn viên / hãng / liên quan) |

## Phân trang (quan trọng)

Site **không** có `?page=`. Danh sách cuộn vô hạn bằng cursor:

- Trang 1: HTML tĩnh (`/search/hottest`, `/search/newest`, `/categories/<slug>`…).
- Trang 2+: `GET <data-endpoint>?cursor=<ts>&code=<code>` — mỗi trang phải đi tuần tự từ trang 1.
- Vì vậy `pg=N` tốn **N-1 request**; module cắt trần `MaxPage = 30` (trang > 30 trả list rỗng).
- Kết quả cache 10 phút theo `(search,c,pg)` nên bấm lại không fetch lại.

## Stream

- `data-media` trong trang detail chứa `master.m3u8` trên CDN riêng `b6.<ip>.xyz`.
- CDN **bắt buộc `Referer: https://omgjav.com/`** (thiếu → Cloudflare 403), nên module bật
  `streamproxy = true` + `headers_stream` Referer/UA; route video 302 sang `HostStreamProxy`.
- Playlist là master 3 variant (360/480/720p), segment đuôi `.jpeg` nhưng là TS thật
  (content-type `image/jpeg`) — proxy chuyển tiếp bình thường. Không có `EXT-X-KEY`.

## Menu

Dòng 1 Tìm kiếm · Dòng 3 `Danh sách` (Mới nhất/Phổ biến) · `Thể loại` (60 mục động) ·
`Diễn viên` (60 mục trang đầu) · `Hãng phim` (submenu Hãng sản xuất/Nhãn/Đạo diễn, bucket nếu >300).
Site không có sort → **không có dòng 2**.

## Verify (2026-11-30)

- `check.sh`: 0 error.
- Home 36 item · `pg=2` 36 item · `c=cat:solo` 36 · `c=act:hatano-yui` 36 ·
  `c=std:maker/moodyz` 36 · `?rel=` 12 · search 36.
- `popup.sh omgjav`: **PASS** — genres 4 nhóm / 26 chip, rel 12 item.
- `play.sh` route `/omgjav/video.m3u8?uri=/v/MIDA-849`: **PASS (~90%)** — h264 640x360,
  decode 5 s đầu + 5 s cuối, 3/3 segment qua Lampac, không key, cold 0.35 s.
