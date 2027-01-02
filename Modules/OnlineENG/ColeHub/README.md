# ColeHub bridge

Module OnlineENG đọc addon Stremio **Cole Hub** (`https://300475.xyz`) — một
aggregator nhiều nguồn (Cole Server, Xem20, Film4k, NguonC, ViCDN, KhoPhim, CLB
Phim Xưa, Coivl, Vsmov, ...). Lampac chỉ gọi API Stremio chuẩn qua HTTP, không
chạy Node.js trong tiến trình hoặc WebView.

## Cấu hình

Manifest URL được tạo từ trang cấu hình của Cole Hub và có thể chứa token /
UUID / API key — **không** đưa vào Git, log hoặc chat công khai. Nhập trong
`init.conf` hoặc AdminPanel:

```json
"ColeHub": {
  "enable": true,
  "manifest": "https://300475.xyz/u/<token>/manifest.json",
  "streams": true,
  "streamproxy": true,
  "timeoutSeconds": 30,
  "maxStreams": 100,
  "cacheSeconds": 120,
  "detailedLabels": true
}
```

- `manifest` — URL `/u/<token>/manifest.json` lấy từ trang 300475.xyz
  (nguồn + chất lượng cấu hình sẵn trong token).
- `streams` — bật/tắt resource stream. `subtitles` mặc định `false`
  (Cole Hub hiện không cung cấp subtitle resource; 404 nếu bật).
- `detailedLabels` — nhãn card kiểu `2160p • Cole Server • 7.63 GB • H.264 • AAC 5.1`.
- `streamproxy` — chỉ ảnh hưởng link trực tiếp; stream đi qua route riêng
  `/lite/colehub/*` (302 tới CDN của Cole Hub).

## Luồng phim bộ: Season → Episode → popup chọn nguồn

1. Mở phim bộ (`serial=1`) liệt kê mùa (`SeasonTpl`, dựa TMDB/Cinemeta),
   bấm mùa liệt kê tập (`EpisodeTpl`, `method="call"` — lazy).
2. Bấm tập gọi `/lite/colehub/episode` → server gọi
   `/stream/series/{id}:{s}:{e}.json` → trả JSON `quality` (mỗi FILE một dòng).
3. Plugin client `colehubeppick.js` chặn `Lampa.Player.play` và hiện popup
   native `Chọn nguồn`; chọn dòng nào phát link đó, Back phát link đầu tiên.
4. Link `.mkv` đi hook GStreamer (`/gst/add`) để transcode; `.mp4`/`.m3u8`
   phát trực tiếp; link không đuôi → `/lite/colehub/video` (302).

## Route đầy đủ

- `GET lite/colehub` — tìm kiếm/liệt kê phim (movie, series seasons, episodes).
  Tham số: `stremio_id`/`tmdb_id`/`imdb_id`/`id`, `title`, `original_title`,
  `serial=1`, `s` (mùa), `e` (tập), `stream_source` (lọc theo nguồn),
  `play=true` (chuyển thẳng tới link phát), `checksearch=true` (Online events).
- `GET lite/colehub/episode` — resolve một tập: `stremio_id`, `title`,
  `original_title`, `s`, `e`, `stream_source`, `play=true`.
- `GET lite/colehub/video` / `file.mkv` / `file.m3u8` / `file.mp4` — đổi
  `u` (URL stream mã hoá) thành 302 tới CDN.
- `GET lite/colehub/subtitles` — resource subtitle (mặc định tắt).

## Ghi chú đo được (2026-01-02, curl_cffi chrome124)

- Manifest cần token `base64url(JSON config)` — config gồm `v,sources,
  qualities,maxStreams,dedupe,hotCatalog,catalogs`. Không có token hợp lệ →
  `/u/.../manifest.json` 404.
- `/stream/movie/{id}.json`: `id` nhận cả `tt...` (14s) và `tmdb:<id>` (4s).
  `/stream/series/{id}:{s}:{e}.json` — id `tmdb:...` không trả stream, `tt...`
  trả được → module tự thử `PreferImdbId` khi rỗng.
- Stream URL dạng `https://300475.18700/x/<b64>.<hash>` → 302 2 hop tới CDN
  (`telehub.*`, `nguonc-...workers.dev/proxy/...`). Phát được.
- Catalog hot (`sourcehub-hot`, 30 item) không phân trang (`skip` không đổi
  kết quả), search catalog `sourcehub-search` nhận path
  `/catalog/movie/sourcehub-search/search=<q>.json` (query `?search=` không
  có tác dụng). Catalog theo nguồn (`sourcehub-<source>-...`) chỉ trả mục
  mới nhất, không search/skip.
- `subtitles` resource: 404 trên Cole Hub → module mặc định `subtitles=false`.
