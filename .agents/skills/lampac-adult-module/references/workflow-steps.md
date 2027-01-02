# Quy trình triển khai chi tiết (bước 1–6)

> Tách từ SKILL.md để giữ ngữ cảnh gọn. Nội dung giữ nguyên bản gốc; luật cứng và nguyên tắc bắt buộc nằm trong SKILL.md. Skill: lampac-adult-module.

## Quy trình triển khai

### 1. Khảo sát

1. Xác định tên module, host chính thức, URL danh sách, URL chi tiết, endpoint player, định dạng stream và header bắt buộc.
1b. **Dò hết danh mục của site** (`/genres`, `/studios`, `/actors`, `/directors`, `/labels`, `/series`, …) — xem mục 9a. Site nào cũng có ít nhất genre + studio; menu nav chỉ hiện vài chục mục trong khi trang taxonomy có 300+. Bỏ qua bước này thì menu bàn giao thiếu.
1c. **Vét taxonomy ẩn trong menu sổ** — mọi `<select>`, form GET nhiều field, dropdown filter trên home/category/tag/search. Mỗi `<option value>` là một category/tag/sort mà menu nav không có. Xem `categories-genres.md` §9a-0.
1d. **Lập bảng sort cho TỪNG thành phần** — home, mỗi category, mỗi tag, search: thử từng giá trị sort trên từng context rồi ghi lại cái nào thật sự đổi tập phim. Một sort ăn ở `/` có thể chết ở `/tag/x/`; đừng suy từ context này sang context khác.
2. Đọc ít nhất một module dynamic gần giống trong `Modules/Adult/`, rồi đọc các kiểu dùng chung trong `Shared/`.
3. Kiểm tra loader dynamic, route convention, `SisiSettings`, `PlaylistItem`, `MenuItem`, `Bookmark`, `BaseSisiController`, `Staticache`, cache và proxy helper trong repo.
4. Kiểm tra source hiện tại và runtime hiện tại trước khi tạo file mới. Tái sử dụng pattern đang được repo sử dụng thay vì tự đặt API mới.

### 2. Tạo cấu trúc module

Tạo `Modules/Adult/<Name>/` với các file cần thiết:

- `manifest.json`: `name`, `description`, `version`, `author`, `site`, `enable`, và `dynamic` khi loader hỗ trợ.
- `ModInit.cs`: đăng ký module, cấu hình runtime, cập nhật config và huỷ event.
- `Service.cs`: URL, HTML/JSON parsing, playlist, media detection, menu và helper thuần.
- `Controller.cs`: route, HTTP lấy dữ liệu, cache, resolve stream và trả kết quả.
- `README` hoặc fixture chỉ khi repo yêu cầu; không tạo tài liệu thừa.

Tên `namespace` phải là `<Name>`, route chính phải là chuỗi lowercase của module, ví dụ `/viet69kz`. Không để route trùng module khác.

### 3. Viết manifest và ModInit

`manifest.json` phải là JSON hợp lệ, có `enable: true` khi module được bật và `dynamic: true` nếu module được loader dynamic nhận diện.

`ModInit` phải:

- Implement đúng `IModuleLoaded` và `IModuleSisi` nếu loader yêu cầu.
- Khai báo `SisiSettings`, `modpath`, `Invoke`, `Loaded`, `Dispose` và cập nhật config.
- Dùng `ModuleInvoke.Init`, `HeadersModel.Init` và `EventListener.UpdateInitFile` theo convention hiện tại.
- Đặt `displayindex` cho nhóm module mới **liền mạch, gần nhau** (xem bảng dưới).
  Trùng `p` **không phải lỗi** — chỉ cần biết hành vi (mục "Trùng index").

**`displayindex` = thứ tự hiển thị trong app** (SISI list màn hình chính). Ghi 2 chỗ
và phải **trùng nhau**, vì không biết bên nào thắng khi merge:

- `ModInit.updateConf()` → `new SisiSettings(...) { displayindex = NN, ... }`
- `~/lampac-run/init.conf` → mục `"TênModule": { ... "displayindex": NN }`

`init.conf` là **nguồn** (Core đọc nó, cache 1s); `current.conf` chỉ là bản dump
Core ghi lúc khởi động → **không sửa current.conf**. Không ghi là rơi `-1` → đứng cuối.

Bảng nhóm đang dùng (đọc ngược từ `/sisi/`):

| index | nhóm |
|---|---|
| 2–19 | **nhóm tự làm, liền mạch**: JavHD, JavGuru, JavTsunami, JavMoi, PubJav, Javtiful, MissAV, VietSexBlog, xNhau, 85po, Viet69z, Viet69kz, Phe69, HeoVl, SexDep, Vlxx, TopGai, Tazzly |
| 20–31 | tube quốc tế: pornhub, xvideos, xhamster, xnxx, spankbang, eporner, porntrex, tizam, hqporner |
| 44–45 | BigBoss, Xasiat |
| 60–63 | BongaCams, Runetki, Chaturbate, cam4 |
| 100+ | anime, 300+ phim, 500+ series, 1000+ embed |
| 1076–1081 | nhóm ENG tự làm: VidCore, VidFast, VidNest, Vidrock, VaPlayer, VixSrc |

**Trùng index không phải lỗi.** Hai module cùng `p` không hỏng gì: SISI tự
đẩy thằng thứ hai xuống hàng kế tiếp, vẫn hiện đủ, vẫn bấm được. Đã quan sát
thật: `vietmup` (gốc) = 10 và `xNhau` (tự làm) = 10 → app hiện `xNhau` rồi
`VietMup` ngay dưới. Vì vậy:

- **Đừng dồn cả nhóm sang khoảng trống chỉ để né trùng.** Cái quan trọng là
  **nhóm tự làm liền mạch và gần nhau**, không phải mỗi số đều độc quyền.
- Trùng với **module gốc** (file `Modules/NextHUB/sites/*.yaml`) thì cứ để,
  **không sửa file của bên gốc**.
- Trùng với module gốc ở giữa nhóm tự làm thì hợp lý hơn là dồn nhóm xuống
  cuối — dồn xuống cuối làm nhóm mất vị trí đầu danh sách.

`p, p+1, p+2` không được chạm giá trị đang dùng bởi nhóm khác. Xác minh sau khi
đổi (phải là `index`, không phải tên):

```
curl -s http://127.0.0.1:9118/sisi/ -o s.json
node -e 'const d=require("./s.json"),c=d.channels||d,
l=Array.isArray(c)?c:Object.values(c).flat();
l.map(x=>({t:x.title,i:x.displayindex})).filter(r=>typeof r.i==="number")
 .sort((a,b)=>a.i-b.i).slice(0,25)
 .forEach(r=>console.log(String(r.i).padStart(4),r.t))'
```

Hai nguồn để biết module nào **gốc**, module nào **tự làm** (không cần mạng):

1. `~/lampac/Modules/NextHUB/sites/*.yaml` — 59 module gốc dạng YAML.
2. So `~/lampac/Modules/` với mirror sạch `~/lampac-src/Modules/`; dir nào chỉ
   có ở `lampac` là tự làm (bỏ qua `*/obj` = build artifact, không phải module).

Sau khi gom, kiểm nhanh bằng cách in `displayindex` của nhóm vừa sửa và so với
`2..N+1` xem có liền mạch không.

- Thiết lập `streamproxy`, timeout, HTTP version và `headers_stream`/`headers_image` khi endpoint cần.
- Dùng `User-Agent`, `Referer` và `Origin` đúng với site; không hardcode header không liên quan.

### 4. Viết Service

Service nên là lớp static, dễ gọi trong test, và có các nhóm chức năng:

- `Uri(host, search, c, pg)`: trim slash, xử lý host mặc định, search, category và phân trang.
- `NormalizePageUrl`: decode HTML, bỏ fragment/query không cần thiết, sửa protocol-relative URL và chỉ chấp nhận host thuộc site được khai báo.
- `NormalizeMediaUrl`: decode escaped slash, sửa URL tương đối và chỉ trả URL media hợp lệ.
- `Playlist`: parse từng item, lấy title/poster/detail URL, URL-encode playlist route và loại trùng.
- `VideoData`: lấy ID và danh sách server từ markup/JSON.
- `StreamLinks`: parse `data.sources`, `file`, `url`, `type`, `iframe`, `embed`; fallback regex chỉ khi endpoint trả JSON/HTML không đổi cấu trúc.
- `IframeSource`: chỉ trả iframe URL hợp lệ.
- `IsMedia` và `IsHls`: nhận `.m3u8`, `.m3u`, `.mp4`, `.m4v`, `.webm`, bỏ query/fragment khi kiểm tra.
- `Menu`: tạo menu search/category/submenu với route local, không trỏ nhầm sang site nhà cung cấp.

Dùng `WebUtility.HtmlDecode`, `HttpUtility.UrlEncode`, `System.Text.Json`, `StringComparer.OrdinalIgnoreCase`, `HashSet` để deduplicate và `IEnumerable`/collection an toàn. Không log HTML, URL đầy đủ chứa query nhạy cảm hoặc response chứa credential.

### 5. Viết Controller

Controller phải kế thừa `BaseSisiController` và dùng các helper sẵn có:

- Route danh sách: `Index(string search, string c, int pg = 1)`.
- Route video giải mã: tên route ngắn, ổn định, nhận `uri` và `q` nếu cần.
- Gọi `IsRequestBlocked` trước khi truy cập mạng.
- Dùng `InvokeCacheResult`, `hybridCache`, `ipkey`, `cacheTime` và `SemaphorManager` để giới hạn request trùng lặp.
- Dùng `httpHydra` trước, sau đó fallback sang `Http.Get`/`Http.Post` với timeout, proxy và headers phù hợp.
- Với player POST, tạo `StringContent` UTF-8 và kiểm tra response/status theo convention.
- Resolve link qua API, iframe hoặc Playwright fallback khi thật sự cần; luôn đóng browser và giới hạn thời gian chờ.
- Với link đã chọn, dùng `StreamRoute`, `HostStreamProxy` và `StreamHeaders`; không trả URL upstream trực tiếp nếu module bật `streamproxy`.
- Trả `PlaylistResult`, `OnResult` hoặc `OnError` đúng kiểu dữ liệu; phân biệt lỗi mạng, parser không có dữ liệu và stream không tồn tại.
- Cache key phải bao gồm module, normalized URL, category/search và page; không cache response rỗng lâu hơn mức cần.
- Nếu `rch` bật, không tự động lách request block; trả `badInitMsg` theo helper chuẩn.

**HAI LUẬT PLAYER (đo thật 2026-11-18, TellyHD):**

- **Bấm là vào player ngay, load sau.** `/vidosik` chỉ fetch 1 trang detail
  (cache 6h) + liệt kê server rồi trả dict — **không resolve, không probe**.
  Resolve nằm trong `/video` của đúng server user bấm, cache theo
  `{mod}:link:{uri}|{label}`. Đo: `/vidosik` cold 0.6s / warm 0.02s, resolve
  sau đó 1.4–2.9s trong khi player đã mở.
- **Đuôi URL trong `/vidosik` = engine của player.** Tách route theo đuôi
  (`/video.m3u8`, `/video.mp4`) và chọn đuôi theo **label server** (Dood/ST →
  mp4, HLS → m3u8), không theo kết quả resolve. Sai đuôi ⇒ app báo
  `manifestLoadError` dù server 200.
- Nguồn HLS có segment đuôi lạ (`.png`) hoặc phụ đề PHP ⇒ tự relay playlist
  qua module (`/hls.m3u8`, `/hls.ts`, `/hls.vtt`), xem `servers-players.md`
  §11c2b. Đừng đẩy playlist thô ra ngoài rồi kết luận "site chết".

### 5b. KHÔNG cần route `video.m3u8` — `OnResult(StreamItem)` tự proxy

Hai pattern cùng cho ra kết quả Lampa phát được:

| Pattern | `vidosik` trả | Route phụ | Dùng khi |
|---|---|---|---|
| Cổ điển | `Json(dict)` → `{"Server 1": "<host>/x/video.m3u8?uri=.."}` | `video.m3u8` → `Redirect(HostStreamProxy(link))` | nhiều server/label |
| Gọn (mẫu: `Sexgenz2`) | `OnResult(cache)` với `StreamItem.qualitys` | **không cần** | 1 server, 1–2 quality |

`BaseSisiController.OnResult(StreamItem)` ghi từng quality bằng `HostStreamProxy(url, headers_stream)` ⇒ client nhận `http://<host>/proxy/<token>.m3u8` (đuôi giữ theo URL gốc — `ProxyLink`: `.m3u8 => .m3u8`) kèm headers stream. URL đã có `.m3u8` nên Lampa chọn HLS và phát luôn.

Hệ quả:

- **Route đặt tên gì cũng được.** `SisiModuleItem(name, conf, plugin)` — tham số `plugin` chỉ dùng để dựng `playlist_url` trong `/sisi`; client đi theo `playlist_url` + field `video` của item, **không** suy route từ tên module. (Ví dụ thật: module `Sexgenz2` chạy route `sgz2`.)
- `PlaylistItem.json = true` ⇒ `video` phải trả `{"qualitys": {...}}` — vidosik vẫn tồn tại, chỉ là route tên khác.
- `bookmark.site` phải bằng đúng `plugin`, nếu không bookmark/history trỏ sai route.

#### ⚠️ BẪY `json = true` ⇒ route `video` phải trả **JSON**, không phải media (ClipSexVn69, 2026-10-30)

Client SISI (`SISI/plugins/sisi.js`) với `element.json === true` làm:

```js
Api.qualitys(element.video, ...)   // → GET <element.video>&json=true → JSON.parse(body)
var qualitys = data.qualitys || data
var video = { url: Api.account(qualityDefault(qualitys), true) }   // qualityDefault = phần tử đầu
```

⇒ **`element.video` phải trỏ tới route trả JSON** (`{"HLS": "<host>/<mod>/video.m3u8?uri=..."}`
hoặc `{"qualitys": {...}}`), **không** phải route trả media/302.

Nếu trỏ thẳng vào route `video.m3u8` (trả `302` → `/proxy/<hash>.m3u8`, Content-Type
`application/vnd.apple.mpegurl`) thì `JSON.parse` **fail** ⇒ `network.silent` gọi error
callback ⇒ client hiện `torrent_parser_nofiles` ⇒ **player hỏng**, dù server-side mọi thứ
200 và segment TS tải bình thường.

**Đo để bác bỏ giả thuyết "lỗi site/CDN"** (chỉ localhost, 0 request ra ngoài):

```bash
curl -sL -o /tmp/q "http://127.0.0.1:9118/<mod>/<route-trong-video>?uri=...&json=true"
python3 -c "import json;json.load(open('/tmp/q'))"   # FAIL => thiếu route JSON
```

Mẫu đúng (2 route): `/<mod>/vidosik` → `Json(dict)`; `/<mod>/video.m3u8` → `Redirect(HostStreamProxy(...))`.
Mẫu gọn (1 route): `/<mod>/vidosik` → `OnResult(StreamItem{ qualitys })` (đã tự proxy).
Xem `Jable/Controller.cs`, `PhimSexVi/Controller.cs`, `SexVietDam/Controller.cs`.

**Liên quan:** m3u8 CDN có token hết hạn ⇒ **chỉ `hybridCache.Set` sau khi verify m3u8 còn live**,
và cache-hit mà verify fail thì phải resolve lại. Cache trước khi verify ⇒ player hỏng cả
chu kỳ cache (30 phút).

### 6. Build và test

Môi trường Termux (kiểm chứng 2026-10-24):

- `dotnet` ở `/data/data/com.termux/files/usr/bin/dotnet` **KHÔNG có SDK** (`dotnet --list-sdks` rỗng) ⇒ `dotnet build` trả `No .NET SDKs were found`. Đừng thử native build nữa.
- SDK thật nằm trong proot Ubuntu: `/opt/dotnet/dotnet`.
- `csc` shim native: `~/lampac-native/csc/csc` — dotnet host ARM64 + Roslyn `csc.dll` mượn từ SDK Ubuntu qua symlink `~/lampac-native/dotnet-host/sdk -> .../proot-distro/containers/ubuntu/rootfs/opt/dotnet/sdk`.
- `/tmp` không dùng được; dùng `$TMPDIR` (`/data/data/com.termux/files/usr/tmp`) hoặc `~/.cache`.

#### 6a. Check nhanh trước khi deploy — csc shim (~2 s, không proot, không bin/obj)

```bash
~/lampac-native/csc/check.sh ~/lampac/Modules/Adult/<Module>
# Shared.dll ở chỗ khác: SHARED_DLL=/path/Shared.dll ~/lampac-native/csc/check.sh <module>
```

- Tự dò ref pack `net10.0` + `Microsoft.AspNetCore.App.Ref`, ref `Shared.dll` của runtime,
  **và mọi `*.dll` trong `~/lampac-run/runtimes/references`** (Playwright, Bcl.AsyncInterfaces,
  HtmlAgilityPack, Jint…) → module dùng thư viện ngoài không báo oan CS0234/CS0012.
  Tên trùng ref pack bị bỏ qua (chống CS1704). Thêm thư mục ref riêng: `REFS_EXTRA=dir1:dir2`.
- Compile `*.cs` (maxdepth 1); in `error CS` (nếu có) + số warning + thời gian; exit 0/1 (2 = thiếu môi trường).
  Log: `$TMPDIR/csc-check-<Module>.dll.log`. Source of truth: repo `termux-check.sh`.
- **Không đọc `.csproj`** ⇒ không bắt lỗi csproj (xem 6b). Không sinh `bin/obj`.
- Bắt buộc bỏ preload Termux: `env -u LD_PRELOAD -u LD_LIBRARY_PATH` (script đã làm sẵn). Thiếu `-u LD_PRELOAD` → `libc.so.6: version 'LIBC' not found`.

#### 6b. Build chuẩn (kiểm tra cả csproj) — proot Ubuntu (~18 s incremental)

```bash
env -u LD_PRELOAD proot-distro login ubuntu -- bash -lc 'cd /data/data/com.termux/files/home/lampac/Modules/Adult/<Module> && DOTNET_CLI_TELEMETRY_OPTOUT=1 /opt/dotnet/dotnet build -c Release --nologo -v q > /data/data/com.termux/files/usr/tmp/opencode/<module>-build.log 2>&1; echo "BUILD_EXIT=$?"; grep -E "error CS|Error\(s\)|Warning\(s\)|Build (succeeded|FAILED)" /data/data/com.termux/files/usr/tmp/opencode/<module>-build.log | head -24'
```

- **BẪY CS5001**: `Sdk="Microsoft.NET.Sdk.Web"` mặc định `OutputType=Exe` ⇒ `Program does not contain a static 'Main' method`. Module là library ⇒ csproj **bắt buộc** `<OutputType>Library</OutputType>`.
- csproj trong `~/lampac` tham chiếu DLL runtime:
```xml
<Reference Include="Shared"><HintPath>/data/data/com.termux/files/home/lampac-run/Shared.dll</HintPath></Reference>
<FrameworkReference Include="Microsoft.AspNetCore.App" />
```
- csproj trong `~/lampac-clean` dùng `<ProjectReference Include="..\..\..\Shared\Shared.csproj" />` + `<OutputType>library</OutputType>`.
- Dọn `bin/obj` sau build (mỗi module ~1 MB; nhiều module sẽ phình).

#### 6c. Vì sao phải check TRƯỚC khi deploy

Module `dynamic: true` được **Roslyn biên dịch lúc app khởi động**. Deploy bản lỗi rồi restart ⇒ log `error CS`, module không load, có khi app không lên. Thứ tự đúng:

sửa code → `check.sh` (2 s) → proot build nếu đổi csproj/thêm file → copy sang `~/lampac-run/module/Adult/<Module>/` → **restart** (xem lệnh dưới) → verify.

**Lệnh restart (bắt buộc chạy sau mỗi pkill):**
```bash
pkill -f "Core\.dll" || true; sleep 3
nohup bash ~/lampac-native/run-lampac.sh > ~/lampac-native/lampac-native.log 2>&1 &
sleep 20
grep "loaded module: <ModuleName>" ~/lampac-native/lampac-native.log | tail -2
```
⚠️ **pkill xong PHẢI chạy `run-lampac.sh` ngay** — không để app chết, agent hay quên step này.

#### 6d. Không để 2 thư mục module cùng tên khác hoa/thường

`SexGenZ/` và `SexGenz/` là **hai module khác nhau** trên Linux. Chỉ 1 bản được deploy nhưng rất dễ nhầm "bản đang chạy" với "bản trong repo". Trước khi sửa, xác định bản đang chạy bằng 3 lệnh:

```bash
ls ~/lampac-run/module/Adult/            # bản thực sự được load
grep -a -i "<module>" ~/lampac-native/lampac-native.log | tail -5
curl -s http://127.0.0.1:9118/sisi | grep -o '"title":"<module>".*'  # xem playlist_url
```

Build Core (trong proot):

```bash
cd /data/data/com.termux/files/home/lampac
git status --short
/opt/dotnet/dotnet --version
/opt/dotnet/dotnet restore Core/Core.csproj
/opt/dotnet/dotnet build Core/Core.csproj -c Debug --no-restore
/opt/dotnet/dotnet publish Core/Core.csproj -c Release --self-contained false
make build
```

Nếu module có project kiểm thử riêng, tạo project tạm dưới `/data/data/com.termux/files/usr/tmp/opencode/`, tham chiếu source/module cần thiết, rồi chạy restore/build/run. Không đưa project harness, publish output hoặc fixture tạm vào repo.

Kiểm tra parser bằng dữ liệu đã lọc cho các trường hợp:

- HTML có title, poster, URL tương đối và protocol-relative.
- Search/category/page không có kết quả.
- JSON có `data.sources`, nhiều server, `type: iframe`, file trùng nhau và JSON không hợp lệ.
- URL không thuộc host được phép, link không phải media, link HLS có query và link upstream lỗi.

`dotnet format` trên native Termux có thể lỗi socket `/tmp/CoreFxPipe_*`. Nếu đó là lỗi môi trường, chạy format qua `proot` chỉ cho file cần kiểm tra; không sửa các lỗi whitespace ngoài phạm vi. `make check` có thể dừng ở `format-check` dù build đã pass.

#### 6e. Xếp module vào đúng nhóm Admin Panel (bắt buộc)

`Modules/AdminPanel/ConfigSectionGroups.cs` (`Catalog`) là **nguồn duy nhất** quyết định
module nằm ở nhóm nào trong `/adminpanel` (`GET /adminpanel/api/groups`). Module mới
KHÔNG được thêm key vào đây sẽ rơi vào nhóm **Khác** (`other`) — người dùng đã phàn nàn
vì 115 module Adult + vài OnlineENG/RUS/system bị rơi vào `Khác`.

Bảng nhóm theo thư mục module:

| Thư mục | Group id |
|---|---|
| `Modules/OnlineVN` | `src-vn` |
| `Modules/OnlineENG` | `src-eng` |
| `Modules/OnlineRUS` | `src-rus` |
| `Modules/OnlineUKR` | `src-ukr` |
| `Modules/OnlineGEO` | `src-geo` |
| `Modules/OnlineAnime` | `src-anime` |
| `Modules/OnlinePaid` | `src-paid` |
| `Modules/Adult` | `src-adult` |
| `Modules/NextHUB/sites/*.yaml` | tự động `src-adult-nexthub` (cuối `Build()`) |
| service cục bộ (DLNA/TorrServer/gst/DevFetch…) | `modules` |
| hệ thống (`DynamicModule`, `lowMemoryMode`…) | `runtime` |

Luật:

1. Thêm key (đúng **tên folder** module) vào `GroupSpec.Keys` của nhóm tương ứng.
2. Khớp key theo case-insensitive: `Build()` map `byLower` để `current.conf` cũ
   (`Autoembed`/`AutoEmbed`, `dujav`/`DuJav`) vẫn gắn vào nhóm.
3. Verify sau khi deploy:
   ```bash
   PW=$(cat ~/lampac-run/passwd)
   curl -s -H "Cookie: accspasswd=$PW" http://127.0.0.1:9118/adminpanel/api/groups | python3 -c "
   import json,sys
   g=json.load(sys.stdin)
   for x in g: print(x['id'], len(x['keys']))
   print('other=', [k for x in g if x['id']=='other' for k in x['keys']])
   "
   ```
   Nhóm `other` phải **không còn** key module mới nào (lý tưởng: rỗng hẳn).
4. Sửa xong `ConfigSectionGroups.cs`: `check.sh Modules/AdminPanel` → copy sang
   `~/lampac-run/module/AdminPanel/` → `nrestart`.
