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
| `/strip?...&co=<tagLanguageXxx>` | lọc quốc gia/ngôn ngữ, AND với `c` (`filterGroupTags=[["<c>","<co>"]]`) |
| `/strip?...&top=<recent\|current-month>&ct=<asia-and-pacific\|europe\|north-america\|south-america\|africa>` | bảng xếp hạng: trang SSR `/top/<gender>/<type>` — `recent` = top giờ toàn cầu (40), `current-month-<ct>` = top tháng theo châu lục (100) |
| `/strip/potok?baba=<username>&id=<streamName>` | trả `qualitys` thật (source/960p60/960p/480p/240p) |
| `/strip/video.m3u8?uri=<variant>` (alias `/strip/hls`) | rewrite playlist MOUFLON → segment URL thật |

## Bảng xếp hạng (đã đo 2026-11-30)

- `/api/front/v5/models/top` (bản cũ) trả **500** → bỏ.
- Dữ liệu top thật nằm trong trang SSR `/top/<gender>/<type>` (`window.__PRELOADED_STATE__`):
  - `recent` → `api.queries["getHourlyTop(...)"].data.tops[].winners[]` (top giờ, **toàn cầu**, 40 model).
  - `current-month-<châu lục>` → `api.queries["getTopModels(...)"].data.pages[].items[]`
    (top tháng, 100 model, có `position`). Site **không** có bảng tháng toàn cầu
    (`/top/girls/current-month` = 404) nên mặc định `asia-and-pacific`.
  - `getTopModels`/`getHourlyTop` chỉ gọi được qua websocket → phải đọc state của trang SSR.
- Fallback khi trang top đổi cấu trúc: `/api/front/models?...&sortBy=stripRanking`.
- Châu lục hợp lệ: `asia-and-pacific|europe|north-america|south-america|africa`
  (không có Châu Đại Dương; `recent-month-*` là tháng trước, không dùng).
- Chọn danh mục / quốc gia sẽ thoát bảng xếp hạng (2 filter này không áp cho trang top);
  chọn châu lục sẽ vào bảng tháng của châu lục đó.

Đo thật (server-side, tạm tắt rhub): `top=recent` → 40 item (`#1 lucie_mehott LIVE`);
`top=current-month` → 100 item (`#1 winter11 Ngoại tuyến`); `top=current-month&ct=europe` → 100;
`sort=men&top=current-month&ct=asia-and-pacific` → 60; menu 5 dòng đúng tiêu đề.

## Quốc gia (đã đo 2026-11-30)

`/api/front/models/liveTags` chỉ có tag `tagLanguage*` (không có `tagCountry*`), nên mục
"Quốc gia" dùng tag ngôn ngữ của site và AND với danh mục — đo thực tế:
`[["tagLanguageVietnamese"]]` → 200/20 model; `[["tagLanguageVietnamese","bodyTypePetite"]]`
→ 200, tập model khác (lọc AND có tác dụng).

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

## Popup + model liên quan (2026-12-06)

- `/strip/genres?uri=<username>~<modelId>`: Giới tính · **tag thật của phòng** theo nhóm
  của API (`specifics` Đặc điểm, `publicActivities` Hoạt động công khai,
  `privateActivities` Hoạt động riêng tư, `mixedTags` Danh mục hỗn hợp — tag ghép `a-b`,
  lọc AND 2 tag) · "Model liên quan". Bỏ tag chung `girls/mobile`.
  (Đo 2026-12-06: mixedTags **khác nhau từng phòng** và ghép từ tag của chính phòng → giữ.)
- `uri` mang sẵn `~modelId` nên popup không phụ thuộc cache list; nếu thiếu thì đọc
  `"modelId"` trong HTML trang room. Route card là `/strip/vidosik?...uri=` (alias của
  `/strip/potok`) vì plugin SISI chỉ parse popup từ URL `vidosik`.
- id/gender của username lấy từ map cache khi list được nạp (`stripchat:ids`, 15 phút);
  related: `GET /api/front/models/<id>/related?limit=60&primaryTag=<girls|men|couples|trans>`.
- `/strip?rel=<username>` trả list model liên quan (1 trang).
- Card: `quality/time = "LIVE"`, ảnh live qua `/strip/img`; `model` + `bookmark` để
  "Thêm vào model yêu thích" (row `/sisi/models`).
