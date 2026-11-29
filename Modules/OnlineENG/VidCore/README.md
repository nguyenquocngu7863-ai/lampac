# VidCore (4K)

Nguồn online **VidCore** — `https://vidcore.io`, host embed có biến thể 4K. Module động
(`dynamic: true`).

> **2026-11-29:** resolver thuần HTTP qua `enc-dec.app` **đã chết** — `enc-vidcore`
> trả URL `/APA91...` mà VidCore giờ đáp `404 Route POST:... not found`, còn
> `dec-vidcore` trả `500 Decryption error: Unsupported state or unable to authenticate data`.
> Player đã chuyển sang Next.js + bảo vệ `VFM3`/`VFS3` (`vm-key-v2`). Module giờ dùng
> **Playwright/Chrome** mở trang và bắt request `master.m3u8` y hệt trình duyệt.
> `apihost` vì thế **không còn được dùng** (giữ lại trong config chỉ để tương thích).

`vidcore.net` ONLY là trang docs CSR; link player thật vẫn là `vidcore.io/movie/{id}`.

## Route

| Route | Chức năng |
|---|---|
| `/lite/vidcore` | Màn hình Lampa (`ViewTmdb`), `method: "call"` |
| `/lite/vidcore/video`, `/lite/vidcore/video.m3u8` | Danh sách server + link phát |

## Luồng resolve

```
PlaywrightBrowser.NewPageAsync("VidCore", UA + Referer, keepopen: false)
  → page.Request += req => if (req.Url.Contains(".m3u8")) found = req.Url
  → goto {host}/movie/{tmdb}  (tv: {host}/tv/{tmdb}/{s}/{e})
  → JS ép <video>.play() nếu headless không tự phát
  → found = https://<cdn>/vd/<TOKEN>/master.m3u8?s=...   (đã đo: moon.goldenkite.top)
  → SplitVariants(found): đọc master, mỗi #EXT-X-STREAM-INF thành 1 quality
  → 4 quality: "VidCore · 4K / 1080p / 720p / 480p" = HostStreamProxy(url, UA + Referer)
```

Kết quả cache 15 phút theo key `vidcore:{movie|tv}:{tmdb}:{s}:{e}`.
Chrome bắt được master **4K 3840x1600** cho `movie/155`; TV `1399/1/1` cũng trả link.

### Về "nhiều server" trong player

Player VidCore có 3 mục chọn: **Supreme / Prime / Super** ("Original audio, 4K" / "4K" /
"Original audio"). Đo 2026-11-29 trên `movie/155`: bấm mục nào cũng ra **cùng một token**
`/vd/SUVjbE1qekV3Q3VQ…` (cùng master, cùng CDN `moon.goldenkite.top` + `wisecanvas.top`),
tức site chỉ có **một nguồn phát**; ba tên kia là nhãn marketing. Thứ thật sự khác nhau
là 4 mức chất lượng trong master playlist → module tách thành 4 quality để người dùng
chọn tay. Tên server không nằm trong props React hay body JSON nào (nằm trong payload
VFS3 đã mã hoá), nên không lấy được nhãn gốc nếu không giải mã VM.

## Cấu hình

```jsonc
"VidCore": {
  "enable": true,
  "host": "https://vidcore.io",
  "apihost": "https://enc-dec.app/api",   // dịch vụ giải mã, TỰ HOST được
  "httptimeout": 25,
  "streamproxy": true,
  "displayindex": 1016
}
```

- `apihost` là điểm **phụ thuộc bên thứ ba**. `enc-dec.app` hiện còn sống (`/api/enc-vidcore`
  trả `200` + `{servers, stream, token}`, ngày 2026-08-31) nhưng chính nó đã **gỡ**
  `/api/enc-mapple` và làm chết nguồn Mapple + provider nuvio. Đổi `apihost` sang instance
  tự chạy là hết phụ thuộc.
- `enabled` (bảng điều khiển, khác `enable` của manifest): `true` để VidCore **vẫn hiện khi
  `disableEng: true`** — giống VidLink. Đặt `false` nếu muốn nó biến mất cùng nhóm ENG.
- `streamproxy` bắt buộc bật: `stream_url` của VidCore cần `Referer` mà APK Lampa không gửi.
- Phụ đề của track VidCore (`result.tracks[]`) **chưa** nối vào `VideoTpl.subtitles`; phụ đề
  đang do StremioSub (`/stremiosub.js`) đảm nhiệm, bật một chỗ là đủ.

## Cài / cập nhật

Module **không có trong `lampac-nextgen.zip`**, nên phải được tạo mới trong Ubuntu:

```bash
bash setup-termux.sh --sync-all     # hoặc --install / --update
lampac stop && lampac start
```

`install_custom_modules()` tạo `/root/lampac/module/OnlineENG/VidCore` + chép
`manifest.json`, `Controller.cs`, `ModInit.cs`. Chủ ý **không** nằm trong `--sync`
(danh sách vá nhẹ) cho tới khi ổn định — xem "Quy trình làm addon" ở README gốc.

## Bài học compile/nạp (đã xác minh trên thiết bị)

`bash vidcore.sh log` cho thấy `compilation VidCore` + `loaded module: VidCore` và **không** có
`error CS` nào — module compile và nạp sạch. Vì vậy khi route trả body **rỗng** mà log không có
dòng `VidCore:` nào, thủ phạm là **exception chưa được bắt**: `config/base.conf` đặt
`"exceptionHandlerLogTarget": "none"`, nên Lampac không ghi lại dấu vết 500 ở đâu cả.
Module giờ tự bắt exception ở mọi bước và tự in log, không phụ thuộc exception handler nữa.
Bật trace toàn cục (tuỳ chọn, ích cho mọi module): thêm `"exceptionHandlerLogTarget": "file"`
vào `init.conf` → xem `/root/lampac/logs/exceptionHandler.log`.

## Đã xác minh trên thiết bị (2026-08-31, mode `chain`)

- `vidcore.io/movie/155` còn sống, cipher bắt được bằng mẫu escaped.
- `enc-vidcore` + `dec-vidcore` trên `enc-dec.app` trả đúng shape.
- **`POST {result.servers}` phải gửi body `{}`** — body rỗng trả về 0 byte. `PostCipher`
  vì vậy thử `{}` trước; body rỗng chỉ còn là fallback cho build cũ.
- Server thực tế trả về: `Supreme, Prime, Orbit, Premiere 4K, Horizon`.
- `result` của `dec-vidcore` có thể là mảng JSON **hoặc một chuỗi JSON đã escape** —
  `Unwrap()` xử lý cả hai (và tránh `JToken.Value<T>(key)` nổ trên `JValue`).

## Kiểm tra nhanh

Cách gọn nhất — script `termux-test-vidcore.sh` ở gốc repo, chạy trong Termux (không cần clone):

```bash
curl -fsSL "https://raw.githubusercontent.com/nguyenquocngu7863-ai/lampac/arena/01a05799-lampac/termux-test-vidcore.sh?cb=$(date +%s)" -o vidcore.sh && bash vidcore.sh
```

| Lệnh | Làm gì |
|---|---|
| `bash vidcore.sh chain` | Dò **5 hop** API bằng curl **trong Ubuntu**, không đụng file, không restart. In ra đúng mắt xích hỏng: trang → cipher → `enc-vidcore` → `POST servers` → `dec-vidcore` → `stream/<data>` → url |
| `bash vidcore.sh install` | Backup rồi chép `manifest.json`, `Controller.cs`, `ModInit.cs` vào `/root/lampac/module/OnlineENG/VidCore` |
| `bash vidcore.sh serve` | Bật Lampac tách tiến trình (log `~/.vidcore-test.log`), gọi `/lite/vidcore` + `/lite/vidcore/video?id=…`, in `error CS` nếu module không compile |
| `bash vidcore.sh rollback` | Trả lại bản backup (hoặc xoá module nếu chưa có backup) |

Mặc định test `TMDB=155` (The Dark Knight). Phim bộ: `TMDB=<id> SEASON=1 EPISODE=1 bash vidcore.sh chain`.
`chain` dùng `enc-dec.app`; đổi bằng `VIDCORE_API=https://… bash vidcore.sh chain`.

Thủ công (nếu không muốn dùng script):

```bash
# route đã được nạp chưa (200/302 = OK, 404 = module chưa vào)
curl -s -o /dev/null -w "%{http_code}\n" "http://127.0.0.1:9118/lite/vidcore?tmdb_id=155&rjson=1"

# log khi resolve
lampac start 2>&1 | grep "VidCore:"
#  VidCore: 3/5 streams (movie:155)  ← có link
#  VidCore: token not found in …      ← site đổi cách nhét token, phải sửa regex
#  VidCore: enc-vidcore incomplete     ← apihost hỏng / bị gỡ endpoint
```
