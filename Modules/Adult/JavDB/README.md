# JavDB (Lampac Adult module)

Nguồn: `https://javdb.com` — cơ sở dữ liệu phim JAV, cung cấp **magnet link** (BitTorrent).

## Đặc điểm

- HTML server-side → parse bằng Regex, không cần Chrome.
- **Không có stream mp4**: mỗi phim trả `magnet:?xt=urn:btih:...`.
  - Client tự mở magnet, hoặc
  - Cấu hình TorrServer trong Lampac để phát qua `/ts/stream`.
- Không bật `streamproxy` (không phải media HTTP).

## Route

| Route | Việc |
|---|---|
| `/javdb` | Danh sách mới nhất (40/trang) |
| `/javdb?pg=N` | Phân trang |
| `/javdb?search=<q>` | Tìm kiếm (`/search?f=all&q=`) |
| `/javdb?sort=date` | Sắp xếp theo ngày phát hành (`sb=1`) |
| `/javdb/vidosik?uri=/v/<id>` | Trả magnet + phim liên quan |
| `/javdb/video?uri=/v/<id>` | Redirect thẳng tới magnet |
| `/javdb/genres?uri=/v/<id>` | Popup nhấn giữ → "Phim liên quan" |

## Parse (đã test 2026-11-30)

- Card: `<div class="item">` → split, rồi lấy `href="/v/<id>"`, `.video-title`, `img src`, `.meta`.
- Đo trên `javdb.com/en`: **40/40 card** parse đúng.
- Magnet: `href="magnet:?xt=urn:btih:<hash>..."`.

## Lưu ý

- Search **phải** dùng `/search?f=all&q=…`; dùng `/?q=` sẽ trả về trang chủ (đã đo).
- Phim có tiếng Nhật trong title là bản gốc — đây là tên phim, không phải UI, nên
  giữ nguyên (luật menu chỉ áp cho `title` menu, không áp cho tên phim).

## Build

```sh
~/lampac-native/csc/check.sh ~/lampac-clean/Modules/Adult/JavDB
cp ~/lampac-clean/Modules/Adult/JavDB/*.cs ~/lampac-clean/Modules/Adult/JavDB/manifest.json \
   ~/lampac-run/module/Adult/JavDB/
lampac nrestart
```
