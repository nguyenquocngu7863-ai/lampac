# F11, F13–F15: JavCt API, sexvietdam, Blogger, gateway source=

> Tách từ SKILL.md để giữ ngữ cảnh gọn. Nội dung giữ nguyên bản gốc; luật cứng và nguyên tắc bắt buộc nằm trong SKILL.md. Skill: lampac-deobfuscate.

## F11. JavCt player API — POST + xor base64 (mẫu cho site tự làm player)

**Nhận diện:** trang detail có `data-source="<filmId số>"` + nút
`switch-source` (mỗi nút 1 `data-id` = episode) + `window.__pt`/`window.__pk`
trong HTML, `main.js` có `$.post('/ajax/player', {episode, filmId, pt})`.
**Ví dụ thật:** `javct.net/v/fc2ppv-4975079` (3 nút FL/US/PM).

**Chuỗi resolve:**
1) `POST <site>/ajax/player` body `{episode=<data-id>, filmId=<data-source>,
   pt=<__pt>}`, header `Origin`, `X-Requested-With: XMLHttpRequest`
   → JSON `{player_enc, next_pt, next_pk}` (hoặc `{player}` thô)
2) `player_enc` = base64 → XOR từng byte với key lặp lại → HTML iframe embed
3) iframe → embed host → công thức theo họ (F1/F2/F4/F5)

```csharp
public static string XorDecrypt(string encoded, string key)
{
    if (string.IsNullOrEmpty(encoded)) return "";
    byte[] decoded;
    try { decoded = Convert.FromBase64String(encoded); }
    catch { return ""; }
    if (string.IsNullOrEmpty(key))
        return System.Text.Encoding.UTF8.GetString(decoded);
    var chars = new char[decoded.Length];
    for (int i = 0; i < decoded.Length; i++)
        chars[i] = (char)(decoded[i] ^ key[i % key.Length]);
    return new string(chars);
}
```

**Hằng số đã đo:** không có hằng số — `__pt`/`__pk` sinh mới mỗi lần tải
trang detail, `next_*` cho request kế tiếp.

**Bẫy:**
1. **Key là `__pk` CỦA TRANG, không phải `next_pk`** của response (`next_pk`
   là khóa cho request kế tiếp). Lộn là giải ra rác, embed null.
2. **`pt` dùng 1 lần** — POST song song cùng `pt` thì chỉ cái đầu sống
   (`403 E_TOK_MISS`). Resolve tuần tự từng server, nối `next_pt`/`next_pk`
   qua. Nút trùng nhãn (FL×2) thì đánh số (FL, FL 2) chứ đừng dedup bỏ.
3. Mỗi nút server là một họ embed khác nhau (FL=Dood, US=UPN, PM=Playmate
   ở phim đã đo) — phải thử hết chuỗi F1/F2/F4/F5 cho mỗi embed, đừng đoán
   họ theo tên nút.

**Đã dùng ở:** JavCt (FL=DoodStream, US=UPN, PM=Playmate trên cùng 1 phim).

---

## F13. Họ 3-nút-server của `sexvietdam.blog` — StreamQQ (`wogplayer`/`vcast`) + PlayHQ

**Nhận diện:** trang detail có `<div id="player-wrapper">` **rỗng** và các nút
`<button class="… set-player-source" data-cdn-name="…" data-source="<url player>">`.
**Ví dụ thật:** `sexvietdam.blog/phim-sex/chi-gai-mong-cong-…-phia-sau`.

**Chuỗi resolve:**
1) GET detail → bắt **mọi** `data-source` (lưu ý attribute `data-source` đứng
   **TRƯỚC** `class` → regex `class="…"…>` bắt hụt, phải bắt ngược).
2) Gọi theo host của `data-source`:

| host `data-source` | cách lấy stream | điều kiện đã đo |
|---|---|---|
| `vcast.name` (nút Alias) | GET url → `window.videoData.sources[0].file` (relative `/videos/<id>/master.m3u8`) → nối host | **Referer BẮT BUỘC** (`None → 403`); `vcast.name` hoặc site ta đều được; **360p**, media playlist thẳng |
| `e.streamforester.name` → 302 `wogplayer.top` | `POST https://wogplayer.top/videos/<id>/config?d=<domain>` header `Content-Type: application/json` → `sources[0].file` = `master.m3u8?d=&e=&s=` | **không cần Referer**; master có **2 variant 360p+720p** trên `mio9ecge.name`; `e=` ~**1h** → lấy config mới mỗi lần |
| `play.playheovl.xyz` (PlayHQ) | xem dưới | ❌ **CDN chết**, đừng dùng |

`<domain>` = `window.videoData.domain` trên trang player (`sexvietdam.blog`).
Đoạn `function c(){fetch('/videos/'+id+'/config?d='+domain,{method:'POST'})}`
nằm trong inline script của chính trang player — **chưa ai test endpoint này**.

### F13b. PlayHQ — đã giải hết nhưng CDN chết (ghi để khỏi mổ lại)

HTML có script 605B **không** obfuscate:
```js
idfile_enc = "53616c7465645f5f…"        // hex, "Salted__" — đổi theo từng phim
idUser_enc = "53616c7465645f5f…"
DOMAIN_API      = 'https://api-play-181024.playheovl.xyz/api/tp1rd'
DOMAIN_API_VIEW = 'https://api-view.vnstream.net/api/view/'
CLENC = 1; DEV_PLAY = ''; VerLoad = '';
$(document).ready(()=>setTimeout(LoadPlay,1000));
```
Script 53KB obfuscate = string-table `_0x8386(idx,key)` + rotate. **Đã đọc hết
logic `LoadPlay()`**, chuỗi resolve:

```
1) idfile = AESdecrypt(idfile_enc, "jcLycoRJT6OWjoWspgLMOZwS3aSS0lEn")   -> ra VIDEO ID
2) iduser = AESdecrypt(idUser_enc, "PZZ3J3LDbLT0GY7qSA5wW5vchqgpO36O")
3) GET DOMAIN_API_VIEW + idfile                        (ping view — KHÔNG cần)
4) payload = JSON{ idfile, iduser, domain_play, platform, hlsSupport, jwplayer }
      domain_play = document.referrer.split('/').slice(0,3).join('/')
   enc  = AESencrypt(JSON.stringify(payload), "vlVbUQhkOhOsfyteyzGeeDzU0BHoeTyZ")
5) sign = MD5(enc + "KRWN3AdgmxEMcd2vLN1ju9qKe8Feco5h")
6) POST https://api-play-181024.playheovl.xyz/api/tp1rd/playiframe
      body: data=<enc>|<sign>   (form-urlencoded)
      Referer: https://play.playheovl.xyz/
7) resp {"status":1,"type":"url-m3u8-encv1","data":"<hex Salted__>","cache":false}
   url = AESdecrypt(data, "oJwmvmVBajMaRCTklxbfjavpQO7SZpsL")   <-- KHOÁ TRẢ VỀ
```
Toàn bộ AES là **OpenSSL `Salted__`** (CryptoJS default: `EVP_BytesToKey` MD5,
AES-256-CBC) — làm được bằng `openssl`/BouncyCastle, **không cần JS**.

**Kết quả đo:** url trả về `https://m3u8-play-181024.playheovl.xyz/m3u8/tp1-rdv1/…`
→ playlist 200 (26 segment, VOD, không cần Referer) nhưng mỗi segment
`play.playheovl.xyz/plhq-rd-tp1v1/…` **302 → `plhq-hn.playvlxx.site`** =
**NXDOMAIN** (DoH `Status:3` ở cả Cloudflare lẫn Google, 5/5 lần giống nhau).
→ **CHẾT TOÀN CỤC**, không phải lỗi fingerprint.

**Bẫy:**
1. Chạy `LoadPlay()` trong `vm` phải define đủ `devtoolsDetector` (nếu thiếu →
   `thongbao("Error Load Lib JS!"); return;` — thoát im lặng, không POST),
   `thongbao`, `document.referrer`, `navigator.platform`,
   `MediaSource.isTypeSupported`, `jwplayer().getEnvironment()`,
   `crypto.getRandomValues` (thiếu → "Native crypto module could not be used").
2. **Decode tĩnh không được**: wrapper gọi wrapper
   (`_0xa8d94c → _0x108da4 → _0x8386`) nên `new Function("_0x8386",…)` ném
   ReferenceError. Phải evaluate trong **cùng vm context** (nơi mọi hàm
   top-level đã có). Kể cả vậy cũng chỉ ra được một phần → **cách nhanh hơn là
   chạy thật với stub và bắt request**, rồi tự gọi `f0002(resp.data, key)` thử
   các hằng số đã đọc được trong bảng chuỗi.
3. `data-mediabook` trong list = **clip preview**, không phải stream.
4. Đừng đoán `master.m3u8` trên host (401/404) — phải qua `/config` hoặc `videoData`.

**Đã dùng ở:** SexVietDam (2 server sống: wogplayer 720p, vcast 360p).

---

## F14. Blogger `video.g?token=` → `googlevideo.com` MP4 (`mbbg.gay` và mọi WP nhúng Blogger)

**Nhận diện:** trang chi tiết có `var sources=["https://<host>/embed/<b64>.html"]`
(host embed thường NXDOMAIN) và AJAX `action=getplayer` trả
`{"data":{"type":"iframe","sources":{"file":"https://www.blogger.com/video.g?token=…"}}}`.
**Ví dụ thật:** `https://mbbg.gay/em-phuong-nhi-cuc-pham-xinh-gai-de-thuong.html`

**Chuỗi resolve:**
1) GET trang chi tiết → lấy `nonce` trong `var wpst_ajax_var = {…,"nonce":"<hex>"}` và
   nguyên chuỗi `var sources=[ … ];`.
2) POST `https://<site>/wp-admin/admin-ajax.php` (form-urlencoded)
   `action=getplayer&source=<sources urlencode>&nonce=<nonce>&server=1`
   → `data.sources.file` = `blogger.com/video.g?token=<TOKEN>` (lấy `token` trong query).
3) POST `https://www.blogger.com/_/BloggerVideoPlayerUi/data/batchexecute?rpcids=WcwnYd&source-path=%2Fvideo.g&hl=en-US&rt=c`
   header `Content-Type: application/x-www-form-urlencoded;charset=UTF-8`,
   `Referer: https://www.blogger.com/`, `X-Same-Domain: 1`
   body `f.req=[[[["WcwnYd","[\"<TOKEN>\",null,0]",null,"generic"]]]]&` (đã urlencode)
   → `)]}'\n\n<len>\n[[["wrb.fr","WcwnYd","<json dạng string>"]]]`
4) parse: bỏ tới ký tự `[` đầu tiên → `root[0][2]` (string) → parse lần 2 → `inner[2]` =
   `[[url_itag18,[18]],[url_itag22,[22]]]`. **itag 18 = 360p, 22 = 720p, cả hai MP4**.

**Hằng số đã đo:**
| thứ | giá trị | kết quả đo |
|---|---|---|
| rpcid | `WcwnYd` | 200, 2 URL googlevideo |
| query **tối giản** (bỏ `bl`,`f.sid`,`_reqid`) | y như trên | 200 — không khác gì bản đầy đủ |
| getplayer `server=1` | 12/12 phim | `type=iframe` 100% |
| getplayer `server=2` / `0` | — | `data` rỗng |
| `curl_cffi impersonate=chrome124` | mọi header biến thể | **403** text/plain rỗng |
| `requests` thường + UA Chrome + `Range` | — | **206** `ftypmp42` |

**Bẫy:**
1. **Bắt buộc HTTP thường** (requests / .NET HttpClient) — impersonate `chrome124`
   bị 403 kể cả khi thêm `Accept: video/mp4`, `Sec-Fetch-Dest: video`, cookie phiên,
   `Origin/Referer` blogger.
2. URL **gắn IP client** (`ip=<IP công khai của máy>`) và **hết hạn ~8h** (`expire`)
   → PHẢI đi qua `HostStreamProxy`, cache ≤ vài phút.
3. `s63.xvideo.lat` (host embed) = **NXDOMAIN** — không mở được; `getplayer` đã
   resolve server-side.
4. Đừng mò trang player Blogger tìm `.mp4`/`m3u8` (0 kết quả) — nó là shell Wiz,
   media chỉ đến qua `batchexecute`.
5. Decode base64 của embed **không** ra token — token chỉ có trong URL blogger.
6. **URL `videoplayback` bị ràng buộc với ĐÚNG User-Agent đã dùng lúc gọi
   `batchexecute`** (đo 4/4): URL tạo bằng `Chrome/124` → `UA124 206` / `UA146 403`;
   URL tạo bằng `Chrome/146` → `UA146 206` / `UA124 403`. Không phải bị chặn vì
   phiên bản Chrome, mà là ràng buộc token↔UA. **Trong Lampac phải xài
   `Shared.Services.Http.UserAgent`** vì proxy luôn ghi đè `user-agent` bằng
   `Http.defaultFullHeaders` (`Core/Middlewares/ProxyAPI.Utilities.cs:115`) — dùng
   UA riêng trong module là proxy 403 chắc chắn, dù upstream trả đúng.

**Đã dùng ở:** Mbbg (`mbbg.gay`).

**Bẫy thêm từ Viet69be (2026-10-04):** clone player của module họ hàng mà không
đối chiếu header proxy ngay từ đầu → user test hỏng 2 vòng. Viet69z và Viet69be
cùng pool phim + cùng backend `emb.cd-vs.com` nhưng proxy khác referer là chết
(`manifestLoadError`): Viet69z gửi `referer: <site>/`, bản clone gửi
`Referer: blogger.com` + UA lạ. **Luật: làm module cùng họ thì diff `Video()`/
`StreamHeaders` với module cũ trước khi giao**, đừng đợi app báo mới soi.

### F14b. Biến thể iframe `s1.uproxy.sbs` (Mbbg, đo 2026-11-16)

Cùng shape F15 nhưng **URL iframe tới từ `getplayer`** (không phải `source='…'`
trong HTML): `{"success":true,"data":{"sources":{"file":"https:\/\/s1.uproxy.sbs\/x\/<b64>.html","type":"iframe"}}}`.
Trang iframe là JWPlayer y hệt qooglevideo → dùng chung `JwPlayerSources`/`sources:{file}`.

**Đo trên 20 phim trang 1 `mbbg.blog`:** 12/20 trả iframe `s1.uproxy.sbs`, 8/20 trả
`blogger.com/video.g?token=…` → nếu chỉ nhận `qooglevideo` thì 12 phim trả
`stream_links` (đúng triệu chứng "một số phát được một số lỗi").

**Bẫy:**
1. Nhận diện **`type:"iframe"` + `file` là URL http bất kỳ** — đừng lọc theo tên host
   (uproxy đổi subdomain `s1`/`s2`…).
2. `sources` trong iframe có thể bọc `enc.<hex>` (`window._0x_dec`): bỏ `enc.`, bỏ
   `.`, **đảo ngược chuỗi hex**, giải hex → byte, XOR byte với key `"o_X1_2Gj"`
   (lặp theo index). Giải ra mới là URL.
3. Label của site **nói sai** độ phân giải (`"720p (MP4)"` trỏ `video_360p.mp4`).
4. Có phim iframe **chỉ có 1 source `DP 1`** = `x1.zzzzz.buzz/xvd/wt/b/<b64>.m3u8`
   → segment là `lh3.googleusercontent.com` với `content-type: image/png` nhưng
   **thân file là TS** (1×1 PNG 72B + `0x47…`). ffmpeg auto-probe báo `png 0x0`
   và proxied URL không có đuôi `.ts` nên `-allowed_extensions` cũng chặn → smoke
   FAIL là **giả**, ExoPlayer/hls.js vẫn phát. Muốn đo đúng: tải segment về file
   rồi `ffmpeg -i file.ts`.

**Đã dùng ở:** Mbbg (`mbbg.blog`, `mbbg.hair`) — `QoogleSources` + `Unenc`.

---

## F15. Gateway `source='…'` → JWPlayer `sources:[{file}]` — họ `qooglevideo`/`gun1.lat`

**Nhận diện:** trang detail KHÔNG có `<iframe>`/`<video>` player, chỉ có một dòng
trong `<script>`: `source='https://<gateway>/…html'`. Mở gateway ra là trang
JWPlayer (`jwplayer.js`) chứa `sources: [{…,"file":"<stream>"}]`. **Đừng nhận
diện bằng tên host gateway** — cùng site có thể dùng nhiều gateway khác nhau
tùy phim.

**Ví dụ thật:** `https://cliphotvn.forum/clip-xxx-sinh-vien-khoai-cosplay.html`
→ `source='https://go.qooglevideo.shop/x/Y2xpcGhvdF9-….html'`;
3 phim khác cùng site → `source='https://s63.gun1.lat/stream/ZTMrOUx6….html'`.

**Chuỗi resolve:**
1) GET trang detail → regex `source=['"](https?://[^'"]+)['"]`, lọc URL chứa
   `qooglevideo` / `gun1.lat` / `/stream/` / `/x/` (mỗi URL = 1 server).
2) GET gateway, header `Referer: <detail>` → HTML chứa
   `sources: [{…,"file":"<stream>"}]`.
3) `file` unescape `\/` → nếu `IsMedia` thì giữ (`m3u8` → itag 22, còn lại 18).

```csharp
public static List<(string movie, string type, string label)> VideoServers(string html)
{
    var ret = new List<(string, string, string)>();
    if (string.IsNullOrWhiteSpace(html)) return ret;
    foreach (Match m in Regex.Matches(html, @"source=['""](https?://[^'""]+)['""]", RegexOptions.IgnoreCase))
    {
        string url = m.Groups[1].Value.Trim();
        if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) continue;
        if (url.Contains("qooglevideo") || url.Contains("gun1.lat") || url.Contains("/stream/") || url.Contains("/x/"))
        {
            if (!ret.Any(x => x.Item1 == url)) ret.Add((url, "0", $"Server {ret.Count + 1}"));
        }
    }
    return ret;
}

public static List<(string file, string label)> JwPlayerSources(string html)
{
    var res = new List<(string, string)>();
    if (string.IsNullOrWhiteSpace(html)) return res;
    foreach (Match m in Regex.Matches(html, @"sources:\s*\[(.*?)\]", RegexOptions.Singleline))
    {
        foreach (Match s in Regex.Matches(m.Groups[1].Value, @"""file""\s*:\s*""([^""]+)"""))
        {
            string file = s.Groups[1].Value.Replace("\\/", "/");
            res.Add((file, ""));
        }
    }
    return res;
}

// IsMedia PHẢI nhìn cả query string: gateway mới trả
// https://go.qooglevideo.shop/gethls.php?l=https://domain113.com/…/output.m3u8
// (đuôi .m3u8 nằm trong query, path chỉ là gethls.php).
public static bool IsMedia(string url)
{
    if (string.IsNullOrEmpty(url)) return false;
    string u = url.ToLowerInvariant();
    if (u.Contains("gethls.php")) return true;
    string base_ = u.Split('?')[0].Split('#')[0];
    if (base_.EndsWith(".m3u8") || base_.EndsWith(".m3u") || base_.EndsWith(".mp4") || base_.EndsWith(".m4v") || base_.EndsWith(".webm"))
        return true;
    return u.Contains(".m3u8") || u.Contains(".mp4");
}
```

**Hằng số đã đo:**
| thứ | giá trị | kết quả đo |
|---|---|---|
| gateway `go.qooglevideo.shop/x/` → `sources:[{file: stream.bytecdn.cfd/…m3u8}]` | 1 phim | vidosik 200, stream HLS `#EXTM3U` qua proxy |
| gateway `s63.gun1.lat/stream/` → `sources:[{message:OK,…,file: go.qooglevideo.shop/gethls.php?l=…m3u8}]` | 3/3 phim | vidosik 200, stream HLS qua proxy |
| Referer gateway = detail page | — | 200 cả 2 host, không cần test thêm |

**Bẫy:**
1. **Hardcode 1 host gateway là chết hàng loạt.** Phim đầu dùng `go.qooglevideo`,
   các phim sau dùng `s63.gun1.lat`, rồi `vidss.cyou` → regex cũ match 0 server
   → `stream_links`. **Luật: bắt mọi `source='https://…'` rồi lọc theo pattern path, không theo host.**
2. **`IsMedia` chỉ check đuôi path là loại mất link `gethls.php?l=…m3u8`.**
   Đuôi media nằm trong query → phải check cả query (hoặc allowlist `gethls.php`).
3. **Playlist trỏ thẳng `video?uri=` không có `q` → `TryGetValue(null)` ném
   `ArgumentNullException` → 500.** Làm route `vidosik` trả JSON qualities như
   Viet69z, và `Video()` fallback `720p` → first khi `q` rỗng.
4. Gateway trả 302 nhưng thân vẫn có `sources` — `Http.Get` của Lampac follow
   redirect bình thường, đừng tự xử lý redirect.
5. **Gateway đời 3 `vidss.cyou`: `file_play = _dec("<enc>", "<key>")`** =
   `XOR(base64(reverse(nodots(enc))), key lặp)`. Tên hàm `_0x_dec` là obfuscate
   (đổi theo lần build) → bắt theo `file_play\s*=\s*\w+\("…","…"\)`, đừng bắt tên hàm.
6. **`total_pages=0` = infinite load.** Tag 1 trang phải trả `1` (parse từ việc
   không có khối `.pagination`; tổng chính xác chỉ có trong title `Trang X trên Y`
   từ pg≥2) thì app mới tắt nút next — không thì user/app cứ xin pg2,3,4… rồi ăn
   toast `playlists`. List rỗng luôn bị `PlaylistResult` ép thành lỗi nên đừng
   cố trả success rỗng.

**Đã dùng ở:** ClipHotVN (`cliphotvn.forum`).

---
