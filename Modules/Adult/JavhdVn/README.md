# JavhdVn — JAV HD Vietsub (javhdz.sh)

Module SISI cho **javhdz.sh** (thương hiệu JavHD VN; `javhd.pro` đăng ký 2016 → 301 sang
`javhdz.sh`). Giao diện + tiêu đề tiếng Việt, HLS 480/720/1080p tự giải mã, HTML server-side,
không cần Chrome.

## Nguồn

| phần | giá trị |
|---|---|
| host | `https://javhdz.sh` |
| route | `/javhdvn` · `/javhdvn/vidosik` · `/javhdvn/video.m3u8` · `/javhdvn/genres` |
| manifest | `dynamic: true`, enable |
| displayindex | 43 |

## Đã đo (2026-12-02)

| mục | kết quả |
|---|---|
| Home | 24 item (mới nhất) |
| Phân trang | `?pg=2..N` → `GET /movies?page=N-1` (JSON `{movies:"<li>…</li>", total:4059}`), 18 item/trang |
| Thể loại | 4 mục site: `/category/censored-2/` (Có che), `uncensored-3` (Không che), `beauty-4`, `uniform-5`; phân trang `…/page/N/`, 18 item |
| Thẻ | 30 tag phổ biến ở home (`/search/<slug>/`), menu "Thẻ phổ biến" cache 6h |
| Tìm kiếm | `/search/<từ-khóa>/`, 13 item (không phân trang) |
| Sort | **site không có sort** → không dựng dòng "Sắp xếp" |
| Player | Server 1: `jwplayer(...).setup({sources:[{file:window.atob("<base64>")}]})` → master m3u8 `p16-sg.tiktokcdn.top`; Server 3/4: `POST /ajax` → iframe embed (VidHide-family) → `POST {embed}/api/stream` lấy `streaming_url` (hoặc giải packer `var links={hls4,hls3,hls2}`) |
| Chất lượng | Master Server 1 trả 480p / 720p / 1080p (đọc `RESOLUTION`; hls.js tự ABR) |
| Header stream | TikTok CDN **bắt buộc `Referer: https://javhdz.sh/`** (thiếu → 403) → đi qua `/proxy/` của Lampac |
| play.sh | **PASS (~90%)** cả Server 1 (h264 480p) và Server 3 (h264 1280x720), decode 5s đầu + 5s cuối |
| popup.sh | **PASS** — genres 3 nhóm / 34 chip, rel 6 item `total_pages: 1` |

## Nhiều server (đo 2026-12-02)

`vidosik` chỉ liệt kê server **resolve được thật** (probe master trả `#EXTM3U`), nên không có nút
chết. Đo trên 10 phim:

| server | nguồn embed | kết quả |
|---|---|---|
| 1 | base64 trong trang detail → TikTok CDN | **OK**, luôn có |
| 2 | asnwish.com / vidara.to | asnwish: CDN `cdn-centaurus.com` timeout; vidara: **OK** (qua `/api/stream`) |
| 3 | vidara.to / morencius.com / dhtpre.com | **OK** khi là vidara (`/api/stream`), morencius hls2 đôi khi `null`, dhtpre 404 |
| 4 | morencius.com / dhtpre.com | đa số hỏng phía site (404 hoặc `hls2:null`) → tự ẩn |

Server 1/2/3/4 là số site gán; module không hard-code host — embed nào trả master sống thì hiện.


## Ghi chú

- Card không in thời lượng → `time` lấy ribbon đầu tiên site in (`Vietsub`, `LTX-Sub`);
  `quality` để `null` (site không in badge chất lượng trên card).
- `/movies?page=N` trả link tương đối (`slug-id.html`, `data/…jpg`) — parser tự ghép host.
- Popup: `?c=category/<slug>` (thể loại) và `?c=search/<slug>` (thẻ); `?rel=` trả 6 card liên quan.
