# Stripchat

Webcam live (Stripchat). Route `/strip`.

## Module info

- **Route**: `/strip`
- **Site**: `https://vi.stripchat.com` (apex `stripchat.com` bị chặn TLS từ server; subdomain `vi.` mở)
- **Type**: live webcam (HLS)
- **Display index**: 63

## Routes

| route | việc |
|---|---|
| `/strip?sort=girls\|men\|couples\|trans&c=<tag>&pg=` | danh sách model từ API `/api/front/models` (60/trang), lọc theo `filterGroupTags=[["<tag>"]]` |
| `/strip/potok?baba=<username>&id=<streamName>` | trả `qualitys` thật (source/960p60/960p/480p/240p) |
| `/strip/video.m3u8?uri=<variant>` (alias `/strip/hls`) | rewrite playlist MOUFLON → segment URL thật |

## Video thật (đã đo bằng Chrome, không đoán)

Master live:

```
https://edge-hls.doppiocdn.org/hls/{streamName}/master/{streamName}_auto.m3u8?playlistType=lowLatency
```

Master trả danh sách variant + các tag:

```
#EXT-X-MOUFLON:PSCH:v2:<pkey>
#EXT-X-STREAM-INF:...,RESOLUTION=1080x1440,NAME="source"
https://media-hls.doppiocdn.org/b-hls-19/{id}/{id}.m3u8?playlistType=standard&preferredVideoCodec=h264
```

**Điểm mấu chốt**: request variant mà thiếu `&psch=v2&pkey=<pkey>` thì CDN
trả playlist quảng cáo 12 giây (`#EXT-X-MOUFLON-ADVERT`, chunk `/cpa/v4/`).
Đó là lý do bản trước chỉ play được preview/quảng cáo. Có psch/pkey → playlist live thật.

Playlist variant giấu URL segment trong tag:

```
#EXT-X-MOUFLON:URI:https://media-hls.doppiocdn.org/.../xxx_part0.mp4
https://media-hls.doppiocdn.org/b-hls-19/media.mp4     ← placeholder
```

Gọi thẳng placeholder → 418/404. Quan trọng hơn: token trong `#EXT-X-MOUFLON:URI`
đã bị **XOR mã hoá**, dùng nguyên văn thì CDN trả **404** cho segment. Route
`/strip/video.m3u8` giải mã token rồi mới trả playlist:

```
token = <phần giữa> trong _<số>_<token>_<ts>.mp4
plain = base64_decode(reverse(token))
real  = plain XOR SHA256(pdkey)  (lặp vòng theo byte)
```

`pdkey` tra từ `pkey` (`#EXT-X-MOUFLON:PSCH:v2:<pkey>`) qua bảng của player hiện hành
(mmp v2.8.x). Bảng nằm trong `Service.cs` (`KnownPdKeys`); pkey lạ → không giải mã.
Kết quả segment đã kiểm: **GET 200** (1.4 MB), không còn 404.

## Cấu hình

- `rhub = true`, `rhub_fallback = true`: `stripchat.com` bị chặn TLS từ server
  (`SSL_connect: Connection closed`) → list + fetch playlist phải đi qua client (rch/APK).
- **Host API = `vi.stripchat.com`**: đo trực tiếp từ server **200** (apex vẫn TLS-reset),
  list lấy thẳng không cần jina — `/strip?...` 60 item trong **0.56 s**.
- **Fallback jina** vẫn giữ: nếu `vi.` cũng hỏng thì fetch qua `https://r.jina.ai/<url>`.
  Parser tự cắt wrapper `Markdown Content:` trước `{`.
- `streamproxy = false`: **không** proxy segment. CDN trả 404/403 cho
  HttpClient/curl_cffi (chỉ Chrome/player thật qua được), nên playlist trả URL
  segment trực tiếp để client tự tải.
- `kit = false`.

## Verify (2026-11-29)

- `check.sh`: **0 error**.
- Danh mục (tạm tắt rhub): `c=ethnicityAsian` → 60 item (CreamPuff-, _nobara__, …),
  `c=bodyTypeBBW` → 60 item khác, `sort=men&c=ethnicityAsian` OK, tag rác bị bỏ qua.
- `/strip/potok?id=197467228` (server trực tiếp, tạm tắt rhub): trả **5 quality**
  `source · 960p60 · 960p · 480p · 240p`, mỗi URL kèm `psch=v2&pkey=…`.
- Chrome thật (`x.sh https://stripchat.com/winter11`): request segment
  `…_part0.mp4` → **200 video/mp4**; segment ghép với init → `ffprobe` đọc
  `h264 120x160` (segment KHÔNG bị mã hoá, chỉ playlist bị giấu URL).
- Segment đã giải mã: `curl_cffi` GET → **200** (1.47 MB / 1.34 MB).
- Route playlist cache 2 s (hls.js reload ~2 s/lần) để giảm request CDN; CDN có
  rate-limit theo IP (test dồn dập ~20 request/phút → 403 tạm thời, chờ hết hạn).

## Nguồn dữ liệu

- API list: `/api/front/models?limit=60&filterGroup=presets&primaryTag=…`
- API room: `/api/front/v2/models/{username}` → `item.streamName`, `item.isLive`
- Ảnh: `static-proxy.strpst.com` / `img.doppiocdn.*`
