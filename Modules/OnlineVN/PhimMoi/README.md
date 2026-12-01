# PhimMoi

Nguồn phim Việt bổ sung cho nhóm `Modules/OnlineVN` (cùng `KKPhim`, `VsMov`).
Site: **https://www.phimmoichill.team** (thương hiệu PhimMoi).

Site dựng bằng Next.js nhưng dữ liệu vẫn nằm trong HTML server-side, **không cần
Chrome/Playwright/relay**.

## Nguồn dữ liệu

| Việc | Request | Lấy từ |
| --- | --- | --- |
| Tìm kiếm | `GET /tim-kiem?q=<từ khoá>` | JSON-LD `ItemList` → `itemListElement[].item` (name, alternateName, url, thumbnailUrl, datePublished) |
| Chi tiết | `GET /phim/<slug>` | JSON-LD `TVSeries`/`Movie` + các link `/xem-phim/<slug>/<tập>/<lang>?server=<srv>` |
| Phát | `GET /xem-phim/<slug>/<tập>/<lang>?server=<srv>` | URL `.m3u8` có sẵn trong HTML |

Thứ tự ưu tiên tập: `tap-full` trước, rồi `tap-1..N`. Với phim lẻ, `tap-1` thường
**không có player** (trang rỗng) còn nguồn nằm ở `tap-full` — module tự chọn
`tap-full`; nếu vẫn không thấy m3u8 thì `Video` thử tối đa 4 trang xem khác của cùng phim.

## Routes

| Route | Mục đích |
| --- | --- |
| `/lite/phimmoi` | Tìm kiếm → chi tiết → server (voice) → tập |
| `/lite/phimmoi-search` | Endpoint cho global search của Lampa (spider) |
| `/lite/phimmoi/video` | Trả `VideoTpl` HLS qua `HostStreamProxy` |
| `/lite/phimmoi/video.m3u8` | Như trên (đuôi `.m3u8` để app nhận là HLS) |

## Verify (2026-12-01)

- `check.sh` compile: 0 error.
- `online.sh phimmoi` → **PASS** (link đầu 200, 2.4 s).
- `play.sh` phim lẻ *Ma Trận: Hồi Sinh*: **PHÁT ĐƯỢC** (ffmpeg decode qua route Lampac).
- `play.sh` phim bộ *100 Ngày Lừa Dối* tập 1: **PHÁT ĐƯỢC**.
- Tìm kiếm: `Mắt Biếc` → 1 item (2019, Vietsub); `avatar` → 21 item; `The Matrix` → *Ma Trận: Hồi Sinh*.

## Ghi chú

- `phimapi.com` (KKPhim) và `phim.nguonc.com` (NguonC) không dùng lại được: OPhim (`ophim1.com`)
  đã chết ("website has been stopped"), còn NguonC player `streamc.xyz` + CDN segment chặn
  Cloudflare theo TLS fingerprint (403 cho HttpClient và cả Chrome headful, chỉ qua
  curl-impersonate) → không khả thi server-side.
