# Xasiat (alias `xas`)

Module riêng cho `www.xasiat.com`, tách ra từ NextHUB (site `xasiat.yaml` đã disable).

## Đường dẫn

| endpoint | ý nghĩa |
|---|---|
| `/xas` | danh sách: mới nhất / hay nhất / phổ biến, tìm kiếm, danh mục |
| `/xas?c=tag/<slug>` | lọc theo tag |
| `/xas?c=cat/<slug>` | lọc theo category (`/categories/<slug>/`) |
| `/xas?c=model/<slug>` | lọc theo diễn viên (`/models/<slug>/`) |
| `/xas/genres?uri=` | popup giữ thẻ: Thể loại / Diễn viên / Kênh / Thẻ + "Video liên quan" |
| `/xas?rel=<uri>` | danh sách "Related Videos" của trang detail |
| `/xas/vidosik?uri=` | link stream (`Full HD` + `SD`) |

## Vì sao phải relay

- `www.xasiat.com` bị chặn ở VN: mọi kết nối trực tiếp (curl_cffi, OpenSSL, .NET) đều
  `SSL_connect / handshake timeout` từ IP máy. Worker `xn-relay` (Cloudflare egress) trả 200.
- Vì vậy **toàn bộ** request (list, detail, popup) đi qua `XASIAT_RELAY` / `XNHAU_RELAY`
  (`https://xn-relay.…workers.dev/www.xasiat.com/...`); `xasiat.com` đã nằm trong
  `Tools/cf-relay/hosts.txt`.
- Link stream (`get_file/...mp4?v-acctoken=...`) cũng bọc relay; worker trả `200` +
  `accept-ranges: bytes` nhưng **không trả 206** (Range bị origin bỏ qua) nên tua sẽ tải lại
  từ đầu. Phát tuần tự vẫn chạy.

## Parse

- List: `<div class="item">` → `<a href="…/videos/<id>/<slug>/" title>`, ảnh `data-original`
  (fallback `data-webp`), `quality` = `<span class="is-hd…">1080p</span>`,
  `time` = `<div class="duration">1:58:04</div>`.
- Menu: danh mục tĩnh (tag slug) + 3 kiểu sắp xếp: mới nhất / hay nhất (`top-rated`) /
  phổ biến (`most-popular`); phân trang `/<pg>/`.
- Popup: khối `<div class="info-content">` của trang detail chứa link
  `/categories|tags|models|channels/<slug>/`.
- Stream: `flashvars` → `video_alt_url` ("Best Quality" → `Full HD`) và `video_url` ("SD").

## Đo 2026-11-28

- Nguồn dữ liệu: capture qua relay (`~/lampac-native/tmp/capture/xn-relay…/www.xasiat.com`,
  `ome-595…html`, `gravure-idols.html`).
- Trang chủ 40 card; category 25 card; related block dùng cùng markup card.
