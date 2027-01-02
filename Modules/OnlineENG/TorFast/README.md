# TorFast bridge

Module OnlineENG đọc addon Stremio **Tor Fast** (`tfast.giize.com`) — torrent
streaming qua TorrServer hoặc direct P2P. Lampac chỉ gọi API Stremio chuẩn qua
HTTP, không chạy Node.js.

## Cấu hình

Manifest URL là `https://tfast.giize.com/<id>/manifest.json` (id sinh từ trang
`/configure` của Tor Fast). Không đưa URL có token vào Git/log/chat.

```json
"TorFast": {
  "enable": true,
  "manifest": "https://tfast.giize.com/<id>/manifest.json",
  "streams": true,
  "subtitles": false,
  "streamproxy": true,
  "timeoutSeconds": 30,
  "maxStreams": 100,
  "cacheSeconds": 120,
  "detailedLabels": true
}
```

**Quan trọng**: trong `/configure` của Tor Fast phải tắt `gstreamer_enabled`
(tùy chọn "TorrServer hỗ trợ gst build in") — nếu bật, addon trả URL
`http://<torrserver>:8093/gst/<hash>/master.m3u8` mà TorrServer MatriX không
có route `/gst/` → **404**. Tắt đi nó trả URL trực tiếp
`http://<torrserver>:8093/stream/<filename>?link=magnet:...&index=1`.

## Luồng

- `GET lite/torfast` — danh sách stream (movie/series seasons/episodes), lọc
  `stream_source` (nhóm = badge 4K/IMAX/1080p… từ tên stream), `play=true`,
  `checksearch=true`.
- `GET lite/torfast/episode` — resolve một tập → JSON `quality`.
- `GET lite/torfast/video` / `file.mkv` / `file.m3u8` / `file.mp4` — đổi `u`
  thành 302 tới URL stream Tor Fast.
- `GET lite/torfast/subtitles` — resource subtitle (mặc định tắt, addon không có).

Picker client: `torfasteppick.js` (hook `Lampa.Player.play`, route `/lite/torfast/`).

## Đo được (2027-01-02, curl_cffi chrome124)

- Manifest: `id=org.stremio.torfast`, `resources:["stream"]`, `types:["movie","series","anime"]`,
  `idPrefixes:["tt","kitsu"]`, không catalog/subtitles.
- `/stream/movie/tt0816692.json` → **60 stream** (cả series) trong ~1s.
  `name`: `🟢 𝕋𝕆ℝℝ -TF🚀\n[ 4K 💎 ]-[ IMAX ]`; `title`: `💾 110.68 GB - 📺 BluRay - 🎞️ HEVC
  ... 📂 <filename>`; `behaviorHints.filename`.
- URL stream (`http://88.210.13.145:8093/stream/<filename>?link=magnet:...`)
  trả HEAD 200 `video/x-matroska`, `accept-ranges: bytes` — TorrServer cache
  torrent và serve file. Tùy torrent có sẵn trong cache của TorrServer kia hay
  không mà bấm vào mới có tốc độ; không cache thì tải chậm/đợi.
- `stream_source` nhóm: `4K`, `1080p`, … (lấy từ badge tên stream, không phải
  nguồn thật — Tor Fast chỉ có 1 nguồn TorrServer).
