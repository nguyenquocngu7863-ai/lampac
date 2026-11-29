# F17: SupJav — FST/ST/VOE/LUC/F4

> Tách từ SKILL.md để giữ ngữ cảnh gọn. Nội dung giữ nguyên bản gốc; luật cứng và nguyên tắc bắt buộc nằm trong SKILL.md. Skill: lampac-deobfuscate.

## Mục lục

- **F17. SupJav — 3 nút FST/ST/VOE: **cả 3 đã resolve xong (2026-10-06)**** — L25
  - **F17a. Gateway: cookie-chain là bắt buộc** — L41
  - **F17b. Kết quả đo từng nút (không phải lúc nào cũng vậy)** — L61
  - **F17c. StreamTape — 3 bug thật (đã sửa, ST chạy 2026-10-06)** — L75
  - **F17d. Đọc kết quả test `/video` cho đúng** — L143
  - **F17b2. "Hai nút cho hai chất lượng" = ABR tự chọn variant, KHÔNG phải 2 server** — L180
  - **F17b3. VOE — 3 bug chồng nhau, đã sửa xong (2026-10-06)** — L217
    - **Nguyên nhân ① — truyền nhầm URL gateway** — L228
    - **Nguyên nhân ② — Chrome chặn **navigation đi theo redirect**, không chặn host** — L244
    - **Nguyên nhân ③ — proxy **mất User-Agent** khi truyền headers riêng** — L278
    - **Nguyên nhân phụ — cửa sổ chờ quá ngắn** — L302
    - **Bằng chứng đã qua end-to-end (không chỉ 200)** — L308
  - **F17e. Bộ đo + bẫy môi trường (đã tốn thời gian thật — đừng lặp)** — L326
  - **F17f. LUC (LuluStream) — nút mới, công thức chôm từ JavGuru STREAM LU** — L387
  - **F17g. F4 (f4s.top / f4stream / f4scdn) — nút mới JavCt, thay DD (2026-10-09)** — L432

---

## F17. SupJav — 3 nút FST/ST/VOE: **cả 3 đã resolve xong (2026-10-06)**

Ghi lại sau phiên `461337` (Pacopacomama, chỉ 3 nút: FST/ST/VOE) và `461877`
(IPZZ-977, 4 nút: FST/ST/VOE/VAS). **Đọc mục này trước khi kết luận SupJav hỏng.**

Trạng thái cuối (đã đo end-to-end qua `/proxy/<token>`, 3 phim `461125/461459/460902`):

| nút | dạng | kết quả đo |
|---|---|---|
| FST | `.m3u8` | 3 variant `852x480` / `1280x720` / `1920x1080` |
| ST | `.mp4` | `ffprobe` `1280x720 h264`, `206 video/mp4` |
| VOE | `.m3u8` | 1 variant `1280x720`, child `200` 197 KB, segment `206 video/MP2T` (`0x47`) |

Nếu 1 trong 3 nút lại hỏng → đọc đúng mục của nút đó (**F17c** = ST, **F17b3** = VOE,
F1 = FST), rồi đọc **F17e** trước khi quy cho "môi trường".

### F17a. Gateway: cookie-chain là bắt buộc

Nút trên trang: `<a class="btn-server" data-link="<hash>">FST</a>`

```
1) GET https://lk1.supremejav.com/supjav.php?l=<hash>          ← thiết lập session
   Referer: https://supjav.com/<id>.html
2) GET https://lk1.supremejav.com/supjav.php?l=<hash>&c=<hash đảo ngược>
   Referer: https://lk1.supremejav.com/supjav.php?l=<hash>
   → 302 Location: https://<host>/e/<code>#supjav.com@<slug>
```

Bỏ bước 1 → gateway không set cookie → `302` về trang rỗng. Đây là bẫy kinh điển,
`l` và `c` phải dùng **cùng một cookie jar/session**, không phải hai request lạ.

Có 2 dạng kết quả: `302` thẳng ra embed, **hoặc** trả về *shell* (`var OLID` +
`start_player()` iframed `?c=<OLID đảo>`). Shell = chưa resolve được, phải đi tiếp
một hop nữa → nhận diện bằng `IsGatewayShell()` (có `start_player`/`var OLID`, hoặc
HTML ngắn không có dấu hiệu player).

### F17b. Kết quả đo từng nút (không phải lúc nào cũng vậy)

| nút | host sau gateway | cách lấy link | trạng thái (2026-10-06) |
|---|---|---|---|
| **FST** | `fc2stream.tv/e/<code>` | **F1** packer → `var links` | ✅ server-side. `hls2` 200, `hls3` **403 CF** |
| **ST** | `streamtape.com/e/<id>` | `#robotlink` — nhưng **bắt token nhánh script**, không phải div | ✅ **đã sửa** — xem F17c |
| **VOE** | `voe.sx/e/<code>` → host VOE xoay tên | JWPlayer trong trang host VOE | ✅ **đã sửa** — xem F17b3 |
| **VAS** | `vvaassjjav.xyz/e/<code>` | `POST /api/stream` → `streaming_url` | ✅ server-side (HLS). Chỉ có ở phim mới |

`hls2` của FST có token dạng
`?t=<base64>&s=<epoch>&e=<ttl>&f=<fingerprint>&srv=&p1=&p2=&asn=` — **mọi request
phải dùng cùng session `curl_cffi` impersonate chrome**, tách session là `403`
(biểu hiện y hệt hls3 chết, dễ chẩn đoán nhầm).

### F17c. StreamTape — 3 bug thật (đã sửa, ST chạy 2026-10-06)

> **Sửa ghi chú cũ:** bản ghi trước nói `{"status":500}` là IP-bound / chặn bot và
> "đừng probe lại nữa" — **SAI**. Nguyên nhân gốc là đọc nhầm token. Đừng lặp lại kết
> luận "IP/môi trường" trước khi đã thử đủ mọi biến thể payload.

**Bug ① — đọc nhầm token (nguyên nhân gốc của `{"status":500}`).**
Trang embed chứa **2 token**, cùng `id`/`expires`/`ip`, chỉ khác **3 ký tự cuối**:

| token lấy từ | giá trị đo | `get_video` |
|---|---|---|
| `<div id="robotlink">` (cũ, script ghi đè) | `8OgFmixnscde` / `i76WOJrKMcde` | `200 {"status":500}` (cả `streamtape.com` lẫn `strtape.cloud`) |
| script `robotlink.innerHTML = 'A'+('B').substring(n)` (mới) | `8OgFmixnsgpk` / `i76WOJrKMcff` | **`302` → `https://<n>.tapecontent.net/radosgw/…`** ✅ |

→ `status:500` do **token cũ**, không phải IP, không phải bot. Regex phải bóc nhánh
script, `div` chỉ là fallback cuối:

```csharp
// .substring(n) áp vào PHẦN TRONG ngoặc TRƠN, không áp vào cả biểu đồ.
foreach (Match m in Regex.Matches(html,
    @"robotlink'\)\.innerHTML\s*=\s*'([^']*)'\s*\+\s*\('([^']*)'\)((?:\s*\.substring\(\d+\)\s*)*)",
    RegexOptions.IgnoreCase))
{
    string tail = m.Groups[2].Value;
    foreach (Match s in Regex.Matches(m.Groups[3].Value ?? "", @"substring\((\d+)\)"))
    {
        int n;
        if (int.TryParse(s.Groups[1].Value, out n) && n >= 0 && n <= tail.Length)
            tail = tail.Substring(n);
    }
    url = m.Groups[1].Value + tail;   // vd "//streamtape.com/get_video?id=…&token=…ff"
}
```

Regex của PubJav (`robotlink.{0,4}\.innerHTML\s*=\s*'[^']*get_video\?'\s*\+\s*\('([^']+)'\)`)
**trả `NULL`** trên embed này — đã đo, đừng copy qua mà không kiểm.

**Bug ② — fetch lại `/e/<id>` → `404` → ST chết.** Gateway **đã trả sẵn** HTML embed
(`30445 B`, có `#robotlink`). Code cũ lại `GetHtmlAsync("https://streamtape.com/e/"+id)`
để đọc token: URL ngắn đó **404** (StreamTape cần `/e/<id>/<slug>`) → không có
robotlink → trả `null`. Fix: **boc token truc tiep tu `gw`**, chỉ fetch lại khi `gw`
không có `robotlink` (`HasRobotLink(gw)`).

**Bug ③ — `get_video` trả `302` nên verify fail.** `VerifyLinkAsync` làm HEAD, thấy
`302` (không phải media) → reject → `/video` 503. Phải **follow ra URL CDN trước** rồi
mới trả app:

```csharp
curl -sL --http1.1 --compressed --connect-timeout 8 --max-time 10 -A "$UA" -e "$REF" \
     -r 0-0 -o /dev/null -w '%{url_effective}' -- "$TOKEN_URL"
// -> https://<n>.tapecontent.net/radosgw/<id>/<path>.mp4   (không tải 1GB)
```
`Referer` cho API = URL embed lấy từ `<meta name="og:url">` (**`name=`, không phải
`property=`** — đã dính).

**Bẫy probe tự dính:** `robotlink` có dạng `/streamtape.com/get_video?...` (dấu `/` đầu
= **relative**). Ghép cứng `https://streamtape.com/` + path → `…/streamtape.com/streamtape.com/…`
→ `404`, và `404` đó là **lỗi probe của mình**, không phải link chết.
Sửa: `"https://" + raw.TrimStart('/')`.

**Tái dùng ở SexTb (nút ST, 2026-10-08):** copy y nguyên `StreamtapeMp4` +
`CurlFinalUrl` sang `SexTb/Service.cs`. Embed Streamtape của SexTb đi qua
`/ajax/player` (player_enc XOR) → `playerHtml` đã chứa sẵn trang embed có
`#robotlink` nên thường bóc trực tiếp được, chỉ fetch `streamtape.net/e/<id>`
khi thiếu (Http direct trước, proxy sau). Verified phim IPZZ-576:
`302 → 206 video/mp4 1.6GB`. FL cùng phim chết upstream thật (ryderjet báo
"File is no longer available as it expired") — module trả 503 đúng, đừng cố.

### F17d. Đọc kết quả test `/video` cho đúng

**Trạng thái code (từ 2026-10-05, theo lệnh của user): fallback ĐÃ TẮT.** Vòng
`foreach (label in order)` trong `Video()` bị gỡ, giờ chỉ:

```csharp
if (string.IsNullOrEmpty(q) || !links.TryGetValue(q, out string packed))
    return OnError("stream_links", refresh_proxy: true);
```

Bấm nút nào chỉ thử nút đó; hỏng thì `503`, **không** đá sang nút khác. Muốn bật lại
thì bỏ điều kiện `!` ở `TryGetValue` (comment trong code đã ghi sẵn).

Ý nghĩa khi đọc số đo:

- **Hồi còn fallback** (trước 2026-10-05): `/video.m3u8?q=ST` trả
  `200 application/vnd.apple.mpegurl` **không có nghĩa ST sống** — đó là master của
  FST phục vụ dưới tên nút ST (`md5sum` 3 body ra **1 hash duy nhất**). Bằng chứng
  fallback còn bật: `FST→302, ST→503, VOE→503` (thay vì cả 3 `302`).
- **Sau khi tắt fallback**: `503` = nút đó thật sự chưa resolve. Muốn biết nút nào
  thật sự sống thì so **nội dung**, không so status:

| muốn biết | đo cách nào |
|---|---|
| 2 nút có phải **1 nguồn** không | `md5sum` body master → trùng = 1 nguồn |
| nút đó có **thật sự** là server được gọi | so **đuôi token** + **extension**: FST `.m3u8` / ST `.mp4` / VOE `.m3u8` **1 variant** |
| trong 1 nguồn **mấy chất lượng** | `grep -c EXT-X-STREAM-INF` + `grep RESOLUTION` master |

- Vì site chặn bot, `curl` **403/500** ≠ module hỏng. Người dùng test app thật thấy
  cả 3 nút ra hình → module đúng. Screenshot app là bằng chứng, `curl` không phải.

**Đã dùng ở:** `Modules/Adult/SupJav` — `Service.cs` (`StreamTapeMp4`,
`StreamTapeEmbedUrl`, `HasRobotLink`, `CurlFinalUrl`, `VoeEmbedUrlAsync`,
`VoeSourceAsync`, `StreamHgMasters`) + `Controller.cs` (nhánh ST/VOE, header UA,
fallback đã tắt). F17a = cookie-chain, F17c = ST, F17b3 = VOE, F17b2 = cách đọc
chất lượng, F17e = bộ đo.

### F17b2. "Hai nút cho hai chất lượng" = ABR tự chọn variant, KHÔNG phải 2 server

User test (2026-10-05, phim `461337`): ảnh 1 = `1280×720`, ảnh 2 = `853×480`,
cùng duration `01:07:46`. Trực giác: "ST và FST là 2 server thật, mỗi nút một chất lượng".

**Sai.** Master FST (`chk_FST.body`) tự nó đã chứa **3 variant**:

```
BANDWIDTH=612436 ,RESOLUTION=852x480
BANDWIDTH=1371664,RESOLUTION=1280x720
BANDWIDTH=2982069,RESOLUTION=1920x1080
(+ 3 EXT-X-I-FRAME cùng 3 mức)
```

`1280×720` và `853×480` (852×480 làm tròn) **nằm trong cùng một master**. Và
`md5sum chk_FST.body chk_ST.body chk_VOE.body` → **1 hash duy nhất**: 3 route trả
**cùng byte-for-byte** master đó.

→ Hai ảnh là **hls.js chọn variant khác nhau theo băng thông đo được** (ABR), trên
cùng một nguồn. Không phải hai server, không phải ST tách khỏi FST.

**Cách phân biệt đúng (nhớ để khỏi đoán nhầm lần sau):**

| muốn biết | nhìn vào |
|---|---|
| nút nào **thật sự** phát (không rơi fallback) | `md5sum` body master của 2 route → khác nhau = 2 nguồn |
| trong 1 nguồn có **mấy chất lượng** | `grep RESOLUTION` master → đây là variant, không phải server |
| người xem **đang xem** mấy chất lượng | overlay app (resolution + bitrate) |

Suy ra: ảnh 1 (`1280×720`, `Bitrate ~0.12 Mbps`, `Buffer 29 s`) và ảnh 2 (`853×480`)
là player **leo mức / hạ mức** trong master 3 tầng đó. `NaN Mbps` ở overlay chỉ là hls.js
chưa kịp đo, không phải lỗi.

**Bài học:** đừng suy ra "hai server" từ "hai chất lượng". Chất lượng khác nhau là
**biến số trong 1 master**, phổ biến hơn nhiều so với 2 server khác nhau. Trước khi
kết luận 2 nguồn, luôn `md5sum` 2 body trước.

### F17b3. VOE — 3 bug chồng nhau, đã sửa xong (2026-10-06)

> **Sửa ghi chú cũ (và là lý do viết mục này):** bản trước ghi "VOE đang lỗi, chờ
> đợi, đừng sửa", "Playwright trên thiết bị này không dùng được", "đổ môi trường".
> **Cả 3 đều sai.** VOE sửa được trong 1 phiên, và sửa hết trong **1 phiên nữa** sau
> khi dừng việc đổ lỗi.
> - Playwright **chạy được**: Chrome `v154.0.8037.57` headless, launch bình thường
>   (`Chromium: v154.0.8037.57 / headless / True`).
> - Không phải lỗi theo phim, không phải IP, không phải trình duyệt thiếu.
> - 3 nguyên nhân, **cả 3 đều đo được**, không có cái nào là "môi trường".

#### Nguyên nhân ① — truyền nhầm URL gateway

```
FinalUrl(link)  = …/supjav.php?l=<hash>&c=<hash ĐẢO NGƯỢC>   ✅  → 302 sang voe.sx
GatewayUrl(link)= …/supjav.php?l=<hash>                        ❌  → 200 trang shell
```
(`c=` **bắt buộc đảo ngược**. Vòng lặp đầu tui gõ `GatewayUrl(link) + "&c=" + link`
— thiếu đảo — nên đo toàn bộ kết quả sai.)

Hai dạng hop, đã đo:

| URL | status | thân |
|---|---|---|
| `?l=` | 200 | shell 3724 B: `var OLID` + `start_player()` → iframe `?c=<OLID đảo>` |
| `?l=&c=<đảo>` **và** `?c=<đảo>` | 200 | "Redirecting…" 759 B → `window.location.href='https://teresapoliticallearn.com/e/<id>'` |

#### Nguyên nhân ② — Chrome chặn **navigation đi theo redirect**, không chặn host

Chạy **3 test tách biệt** (project probe độc lập `/usr/tmp/oc/pwt`, cùng Chrome +
cùng args + cùng Playwright, ngoài app):

| # | cách vào | kết quả |
|---|---|---|
| A | vào thẳng `teresapoliticallearn.com/e/…` **có** Referer | **200** ✅ |
| B | vào thẳng `teresapoliticallearn.com/e/…` **không** Referer | **200** ✅ |
| C | vào `voe.sx/e/…` để nó redirect sang host VOE | **`net::ERR_BLOCKED_BY_CLIENT`**, `page.Url=chrome-error://chromewebdata/` ❌ |

Cùng host, cùng binary/wrapper, cùng args `init.conf`, cùng Playwright — **chỉ đổi
cách tới**. → Không phải proxy, không phải DNS, không phải Safe Browsing (đã test
`chrome-run.sh --headless --dump-dom`: vào thẳng thì chạy ngon, ra JW Player).
`ERR_BLOCKED_BY_CLIENT` ở đây **không phải** `AbortOrCache` của Lampac
(`Shared/PlaywrightCore/PlaywrightBase.cs:151` regex không khớp host này) và
`NewPageAsync(keepopen:false)` tạo context mới, không dính route của module khác.

**Fix: quyết chuỗi redirect TẠI SERVER rồi đưa thẳng URL cuối cho Chrome.**

```csharp
// 1) curl -L gateway FinalUrl(link)  -> url_effective = voe.sx/e/<id>
// 2) GET voe.sx/e/<id>              -> 759 B, boc JS redirect
for (int i = 0; i < 4; i++) {
    string html = await GetHtmlAsync(url, referer, 8, null, 1);
    var m = Regex.Match(html, @"window\.location\.href\s*=\s*['""]([^'""]+)['""]",
                        RegexOptions.IgnoreCase);
    if (!m.Success) break;                 // trang host cuoi khong con redirect
    url = m.Groups[1].Value.Trim();        // https://teresapoliticallearn.com/e/<id>
}
// 3) VoeSourceAsync(url) -> Chrome vao truc tiep
```
Thất bại thì fallback về `finalGateway` (thua cả chuỗi do bị chặn, không hại gì).

#### Nguyên nhân ③ — proxy **mất User-Agent** khi truyền headers riêng

Chuỗi VOE lấy được master, nhưng **playlist con 403 openresty**. Tách 4 biến thể:

| request tới CDN | kết quả |
|---|---|
| thiếu **query** (`?t=…&e=…&f=…`) | **403** |
| thiếu **User-Agent** | **403** ← trùng triệu chứng |
| có query + UA | **200** |

Nguyên nhân nằm ở `Core/Middlewares/ProxyAPI.Utilities.cs:77`:

```csharp
if (headers == null || headers.Count == 0)
    foreach (var h in defaultNormalizeHeaders) …   // có ["User-Agent"]=Http.UserAgent
else                                               // ← chi gui dung headers da truyen
    …                                              //    KHONG con User-Agent
```

`/video` truyền riêng `("referer", …)` → rơi nhánh `else` → CDN thiếu UA → 403.
**FST không lộ vì `cdn-centaurus` không bắt UA** (trước đó "FST vẫn phát" che mất bug này).

Fix: thêm `("user-agent", ChromeUA)` vào headers khi trả link VOE.

#### Nguyên nhân phụ — cửa sổ chờ quá ngắn

Host VOE phải **reload 2 lần**: lần 1 ghi `permanentToken` vào `localStorage`, lần 2
mới hiện player và phát `m3u8`. Poll 10×700ms (7s) sau `Goto(DOMContentLoaded)` là
**không đủ** → tăng lên 25×800ms = 20s (`/video` cho `timeoutMs=30000`).

#### Bằng chứng đã qua end-to-end (không chỉ 200)

```
master  200 application/vnd.apple.mpegurl  1 variant RESOLUTION=1280x720  (md5 KHÁC FST)
child   200 application/vnd.apple.mpegurl  197 KB
segment 206 video/MP2T                    magic đầu = 0x47 (sync TS hợp lệ)
```
3 nút trên 3 phim (`461125/461459/460902`) đều ra nguồn **khác nhau thật sự**:
FST `.m3u8` 3 variant · ST `.mp4` (ffprobe `1280x720 h264`) · VOE `.m3u8` 1 variant.

**Bài học (quan trọng nhất):** chuỗi lỗi này **không tìm được bằng cách suy luận
trong đầu**. Nó ra được là nhờ **A/B/C tách biến** — mỗi giả thuyết một lệnh đo,
trong đó cái chứng minh "Chrome chạy standalone OK, Playwright chạy OK, chỉ sai khi
đi redirect" là chốt hạ. Phải đo trước, rồi mới sửa.

**Đã dùng ở:** `Modules/Adult/SupJav/Service.cs` (`VoeEmbedUrlAsync`,
`VoeSourceAsync`) + `Controller.cs` (nhánh VOE, header UA).

### F17e. Bộ đo + bẫy môi trường (đã tốn thời gian thật — đừng lặp)

**Endpoint test thật của module:**
```
GET http://127.0.0.1:9118/supjav/video.m3u8?uri=<URL ĐẦY ĐỦ KÈM .html>&q=<FST|ST|VOE>
```
- `uri=461337` (thiếu `.html`) → `503`, **lỗi của người test** chứ không phải module.
  App gửi `uri` = URL đầy đủ (`Service.cs` `NormalizePageUrl` giữ `.html`).
- `uri=https%3A%2F%2Fsupjav.com%2F461337.html` mới đúng.
- Phải đọc `Location` để lấy token rồi **tự tay GET `/proxy/<token>`** — route trả
  `302` chỉ có nghĩa resolve xong, không có nghĩa phát được.

**Cache `fdb` sống qua restart** (`init.conf`: `cache.type=fdb`). Test code mới mà
vẫn dùng phim cũ → đọc kết quả **của code cũ** (10 phút, key `ipkey("supjav:view:"+pageUrl)`).
→ **Mỗi vòng test đổi sang một phim khác** (`461125/461127/461459/460902…` lấy từ
trang chủ). Dấu hiệu dính: đổi code, restart, log y hệt cũ, URL dbg không có tham số mới.

**Lệnh restart đúng** (đã dính 2 lần):
```bash
pkill -f 'Core[.]dll'      # ✅ KHÔNG được gõ "Core.dll": chuỗi lệnh của CHÍNH MÌNH
                            #    chứa pattern đó -> shell bị SIGTERM giữa chừng,
                            #    vô tình huỷ luôn tiến trình vừa khởi động.
cd ~/lampac-native
setsid nohup ./run-lampac.sh > ~/lampac-native/lampac-native.log 2>&1 < /dev/null &
sleep 20
grep -cE "error CS|compilation error" ~/lampac-native/lampac-native.log   # phải = 0
```

**`dotnet build` KHÔNG kiểm code module.** Module (`Modules/.../*.cs`) được
compile lúc **runtime** bằng Roslyn. Build Core/Shared xanh vẫn ra
`error CS` khi chạy. Đã dính: gõ nhầm `System.IO.FileExists` → build "Build succeeded",
restart → `compilation error: SupJav` → app chết luôn. **Luôn đọc log sau restart.**

**Cách ly nguyên nhân — quy trình đã cứu được cả ST lẫn VOE:**
1. Không suy trong đầu. Mỗi giả thuyết = **một lệnh đo**, giữ nguyên mọi thứ khác.
2. Sơ đồ 3 tầng: **nhiên liệu** (Chrome standalone) → **thứ tự** (redirect)
   → **kết nối** (proxy/DNS). Cái nào qua thì khoanh.
3. Chạy probe **ngoài app** khi cần cô lập: `/data/data/com.termux/files/usr/tmp/oc/pwt`
   (console + `Microsoft.Playwright`). Bắt buộc copy `.playwright/` từ
   `~/lampac-run/`; node trong NuGet **chạy không được** (ELF interpreter
   `/lib/ld-linux-aarch64.so.1` không có trên bionic) → lấy bản từ `lampac-run`.
   Chạy bằng `dotnet-host` + seccomp shim:
   ```bash
   N=~/lampac-native; R=/data/data/com.termux/files/usr/var/lib/proot-distro/containers/ubuntu/rootfs
   env -u LD_PRELOAD LD_PRELOAD=$N/libseccomp-shim.so \
     LD_LIBRARY_PATH=/data/data/com.termux/files/usr/glibc/lib:$R/usr/lib/aarch64-linux-gnu:$R/lib/aarch64-linux-gnu \
     $N/dotnet-host/dotnet bin/Debug/net10.0/pwt.dll "<url>" "$N/chrome/chrome-run.sh" "<referer>"
   ```
4. So sánh **cùng 1 lệnh 2 kiểu chạy** (standalone `chrome-run.sh --headless
   --dump-dom --virtual-time-budget=8000` vs Playwright) để phân biệt "host chết" với
   "cách vào chết".
5. **`ERR_BLOCKED_BY_CLIENT` là dấu hiệu mơ hồ.** Đo được nó cho cả **ad iframe**
   (`darnobedienceupscale.com`, `rubiconproject`) — nghĩa là có blocking list trong
   Chrome **dù `--disable-extensions` vẫn bật**, **không** được vội kết luận "Lampac
   đang chặn host này".

**Tách biến thể đã đo cho VOE CDN** (mẫu để làm lại):
```bash
(a) thiếu query → 403      (b) thiếu UA → 403      (c) query+UA → 200
```

### F17f. LUC (LuluStream) — nút mới, công thức chôm từ JavGuru STREAM LU

Site thêm nút `LUC` (phim `463320` 259LUXU-1901 có 5 nút EVS/ST/VOE/VAS/LUC).
Link `data-link` LUC dài **160 hex** (4 nút còn lại 128 hex) — backend khác.

Chuỗi resolve (code đã có trong SupJav, chôm từ JavGuru):
```
final gateway (supjav.php?l=<160hex>&c=<rev>)
  -> HTML embed LuluStream ("- Lulustream.mp4 - LuluStream", file_id=22177709)
  -> Unpack (giong StreamHg, base36) -> jwplayer setup sources:[{file:"https://<*.tnmr.org>/hls2/.../master.m3u8?t=..&s=..&e=28800&f=.."}]
  -> tach variant cao nhat bang curl + UA android (LuluBestVariant)
```
Verified 2026-10-07: master
`wkw3dwshigvf.tnmr.org/hls2/02/04435/0sdch1yv8bku_h/master.m3u8`,
variant `index-v1-a1.m3u8`, HEAD trực tiếp `200 application/vnd.apple.mpegurl`.

**SỬA KẾT LUẬN 2026-10-09 — không phải rate-limit, là gate TLS fingerprint.**
Đo lại có đối chứng trên cùng URL variant, cùng thời điểm: system curl
(direct + proxy) 403, `curl_cffi impersonate=chrome124` (direct + proxy,
kèm/không Referer, kèm/không `Cache-Control: no-cache`) 200 `mpegurl`.
IP và header đều sạch — edge chỉ cho TLS stack của Chrome thật vào lấy
variant/segment (master thì thoáng hơn). App Lampa = Chrome thật nên cho
LU/LUC đi THẲNG (`Redirect` URL gốc, không `HostStreamProxy`): resolve vẫn
server-side (unpack + tách variant bằng curl OK), playback y như web.
Verify: JavGuru STREAM LU + SupJav LUC đều 302 thẳng + app hết
`manifestLoadError`. Kết luận cũ "chờ edge nhả" là SAI — đừng lặp lại.

**BỔ SUNG 2026-10-09 (buổi tối): token chỉ sống khi embed->master->variant
đi liền 1 journey (session + Chrome fingerprint); tách rời là token chết từ
trong trứng.** Module resolve bằng `luresolve.py` (1 session curl_cffi,
file riêng trong dir module, không ghép string trong C#), playback redirect
thẳng, zero pack cache, bỏ warm LU. Edge còn rate-limit IP (dí cả trăm req
là token mới cũng chết) — đo thưa, mỗi lần bấm của user chỉ tốn 3 hit.

Ghi để khỏi mổ lại:
- Đuôi ModInit SupJav có `StripLuluHeaders` (copy JavGuru: bỏ
  accept-language/sec-ch-ua*, UA android, ghim h1) + nhận `tnmr.org` /
  `streamhihi` / `lulu` — giữ để SupJav tự đứng, không phụ thuộc JavGuru load.
- Gateway LUC đi chuỗi `ResolveServerAsync` chung (cookie-chain `?l=` → `?l=&c=`)
  như FST/EVS, không cần nhánh riêng.
- SupJav `Video()` không fallback chain (bấm nút nào phát đúng nút đó) nên LUC
  hỏng trả `503` gọn, không lan sang nút khác.

---

### F17g. F4 (f4s.top / f4stream / f4scdn) — nút mới JavCt, thay DD (2026-10-09)

iframe `https://f4s.top/e/<id>` (player mới, thay fakeplayer DD đã chết
site-wide `We are updating`). Không packer, không AES:
```
GET embed -> data-api="/api/play/<uuid>" (host = embed authority)
  -> GET <host>/api/play/<uuid>?ab=0 (Referer = embed)  ← BẮT BUỘC ab=0
  -> JSON {"url":"/v/<token>","type":"hls","expires_in":300}
  -> GET <host>/v/<token> = 302 sang CDN master `*.f4scdn.com/.../playlist.m3u8`
```
**BẪY #1 (mất nguyên ngày 2026-10-09):** `/api/play/<uuid>` TRẦN (thiếu query)
trả `{"error":"Please disable your ad blocker","adblock":true}` — tưởng IP bị
flag nhưng thật ra player.js gọi `apiUrl() = api + '?ab=<0|1>&r=<referrer>'`,
server coi request thiếu `ab=` là adblock. Chỉ cần `?ab=0` (r= chỉ để analytics).
**BẪY #2:** main host (f4s.top) chặn TLS thường (system curl 000 / .NET treo) —
chỉ Chrome fingerprint (curl_cffi) qua. Nhưng CDN `*.f4scdn.com` chấp nhận
TLS thường → nên **theo redirect `/v/` bằng curl_cffi rồi trả master CDN** cho
app (app/proxy không bao giờ đụng main host). Cả 3 host `f4s.top`,
`f4stream.com`, `f4scdn.com` đều phục vụ embed giống hệt (`/e/<id>`).

Do live + verify 2026-10-09 (phim fc2ppv-4987634, nút F4 #A → 302; master +
variant qua proxy 200). Token sống 5 phút → resolve ở `/video` (lazy),
cache pack 4 phút, KHÔNG cache 10 phút như server khác. Embed/title chứa
`f4stream.com`, `data-video-id` + `data-state="ready"`. SexTB cũng dùng họ
này (iframe `f4scdn.com`/`f4stream.com`) — cùng công thức, api host phải
lấy từ embed authority chứ không hardcode.
