# F1–F3: P.A.C.K.E.R base36, UPN/PP AES-128-CBC, shift-XOR

> Tách từ SKILL.md để giữ ngữ cảnh gọn. Nội dung giữ nguyên bản gốc; luật cứng và nguyên tắc bắt buộc nằm trong SKILL.md. Skill: lampac-deobfuscate.

## F1. P.A.C.K.E.R base36 — StreamHG / Cloudwish / Mycloudz / SupJav

**Nhận diện:** `eval(function(p,a,c,k,e,d){while(c--)if(k[c])p=p.replace(new RegExp('\\b'+c.toString(a)+'\\b','g'),k[c]);return p}('<code>',36,498,'<bảng token>'.split('|'))`
rồi (StreamHG) có bảng token thứ hai cho tên biến.

```csharp
public static string Unpack(string html)
{
    var m = Regex.Match(html,
        @"eval\(function\(p,a,c,k,e,d\)\{[^}]*\}\('([\s\S]*?)',(\d+),(\d+),'([\s\S]*?)'\.split\('\|'\)\)",
        RegexOptions.IgnoreCase);
    if (!m.Success) return null;

    string p = m.Groups[1].Value;
    if (!int.TryParse(m.Groups[2].Value, out int a) ||
        !int.TryParse(m.Groups[3].Value, out int c)) return null;

    var k = m.Groups[4].Value.Split('|');

    for (int i = c - 1; i >= 0; i--)          // GIẢM DẦN
    {
        if (i >= k.Length || string.IsNullOrEmpty(k[i])) continue;
        p = Regex.Replace(p, @"\b" + ToBase(i, a) + @"\b", _ => k[i]);
    }
    return p;
}

// Đổi số nguyên sang chữ trong hệ `a`. KHÔNG dùng value.ToString() cho a > 10.
static string ToBase(int value, int b)
{
    if (value == 0) return "0";
    var sb = new StringBuilder();
    while (value > 0)
    {
        int d = value % b;
        sb.Insert(0, (char)(d < 10 ? '0' + d : 'a' + d - 10));
        value /= b;
    }
    return sb.ToString();
}
```

**Bốn bẫy đã dính, đừng dính lại:**

1. Trong file nguồn, `new RegExp('\\b'+…)` là **3 ký tự** `\` `\` `b`. Regex phải
   là `(?:\\\\)+b` (một hoặc nhiều backslash). Viết `\\b` là **không bao giờ khớp**
   → hàm trả rỗng, `/video` 503 sau 1s mà log vẫn `jsFile=ok` nên tưởng đúng.
   **Test regex ngoài C# trước.**
2. Thay token **theo thứ tự GIẢM DẦN**; tăng dần ra chuỗi rác.
3. Token là số base-`a`; phải quy đổi **từ số nguyên** (`v % b`, `v / b`), đừng
   "đổi chữ số của chuỗi thập phân" — sai ngay, ra `442` thay `6s`.
4. Dùng `MatchEvaluator` (literal) **không** dùng chuỗi thay thế — token có `$`
   sẽ bị hiểu là group reference.

**Sau khi giải — TUYỆT ĐỐI KHÔNG hardcode thứ tự `hlsN`:**

`var links` luôn có **nhiều biến thể trỏ tới các host khác nhau**, và mỗi host có
sống hay chết **riêng biệt** (Cloudflare ban một domain không kéo theo domain
anh em). Thứ tự ưu tiên chỉ đúng với *một* site tại *một* thời điểm.

Số lần đã sai vì hardcode (đừng lặp lại):

| site | key | host | kết quả |
|---|---|---|---|
| JavGuru | `hls4` | relative `/stream/...` | phải nối host player; treo với `--http2` → fallback `--http1.1` |
| **SupJav (FST/fc2stream)** | `hls3` | `vwyn3lxe5fv5.crystalhavenstudios.shop` | **`403` "Website Access Blocked"** (Cloudflare) |
| **SupJav (FST/fc2stream)** | `hls2` | `vwyn3lxe5fv5.cdn-centaurus.com` | **`200`** master → variant → segment `47400010` |

Cái sai lớn nhất: code lấy `masters[0]` với thứ tự `hls4 > hls3 > hls2` → **luôn
cắm vào biến chết** → phim không phát được ở *mọi* phim, trong khi nguyên nhân
tưởng là IP/môi trường. Đừng bao giờ kết luận "hỏng" trước khi thử hết key.

Cách làm đúng — probe từng master, trả về cái đầu tiên thật sự sống:

```csharp
// Service.cs: trả về MỌI master (không cắm masters[0])
foreach (string key in new[] { "hls2", "hls3", "hls4" })   // thứ tự chỉ là hint
    if (kv.TryGetValue(key, out var v) && v.StartsWith("http")
        && !res.Contains(v)) res.Add(v);

// Controller.cs: verify từng cái (HEAD 6s, content-type media) rồi mới trả
var masters = SupJavTo.StreamHgMasters(gw);
for (int i = 0; i < masters.Count; i++)
    if (await VerifyLinkAsync(masters[i], referer)) return masters[i] + "\n" + referer;
```

Master HLS trả `Content-Type: application/vnd.apple.mpegurl` → `IsMediaContentType()`
phải **chấp nhận** `mpegurl`/`mp2t`/`octet-stream`/`video/`/`vnd.apple`, nếu không
sẽ loại nhầm link đang tốt (xem bẫy ở F17).

**Biến thể FapSharing = nút EV trên JavTsunami (2026-10-08):** embed
`fapsharing.com/embed/<id>` (xupload, cookie `file_id`/`aff`/`ref_url` như
LuluStream) → unpack bằng đúng `PackerRx` → `var links={hls2,hls4?,hls3}` +
jwplayer `links.hls4||links.hls3||links.hls2`. Verified JUFE-059:
hls2 = `dramiyos-cdn.com/.../master.m3u8?t=<token>` (200),
hls4 = path relative `/stream/...` ghép **host embed** (200, không phải host
cố định), hls3 = `master.txt`. Resolve = `FapMasters` (copy `HicherriMasters`,
đổi host join) + probe song song `HicherriVariantsAsync` có `refHost` truyền
vào. Rank EV=3 (sau Hicherri), kind HLS.

**VD = Vidara (2026-10-08, phim mới JavTsunami không còn EV).** Site đặt tên
theo `hostAbbr`: `gbiouasou`/`iosbgaigo` → `VD` (cùng bảng còn TV/DS/EV/HG/ST).
Embed `https://<host>/e/<filecode>` → `POST <host>/api/stream`
`{"filecode":"..","device":"web"}` → `streaming_url` master m3u8 (y hệt SupJav
VAS). Nhận diện: host đã gặp + fallback `/e/<code>` trên host lạ (trừ
vide0/dood/turbo/hicherri/fapsharing/tape). Rank VD=3, EV lùi 4, ST=5.

## F2. UPN / PP — AES-128-CBC payload dạng hex (`player.upn.one`, `stb.strp2p.com`)

**Nhận diện:** iframe dạng `https://player.upn.one/#<id>` hoặc
`https://stb.strp2p.com/#<id>`. **Id nằm sau dấu `#`** nên app không lấy được —
nhưng player tự gọi API của chính host nó.

```
1) id = phần sau '#' (bỏ '&' phía sau, trim '/', yêu cầu len > 1)
2) GET https://<host>/api/v1/video?id=<id>       Referer: https://<host>/
3) body là CHUỖI HEX thuần (thường bọc "...")  -> bytes -> AES-128-CBC -> UTF-8
4) ra JSON 17 khoá, trong đó có 3 URL master
```

```csharp
// ĐÃ ĐO & XÁC NHẬN — key/IV không đổi theo phim nên hardcode được.
public const string UpnKey = "kiemtienmua911ca";   // 16 byte
public const string UpnIv  = "1234567890oiuytr";   // 16 byte

public static string UpnDecrypt(string hex)
{
    if (string.IsNullOrWhiteSpace(hex)) return null;
    hex = hex.Trim();
    if (hex.Length % 2 != 0 || Regex.IsMatch(hex, @"[^0-9a-fA-F]")) return null;

    var data = new byte[hex.Length / 2];
    for (int i = 0; i < data.Length; i++)
        data[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);

    using var aes = Aes.Create();
    aes.KeySize = 128;
    aes.Mode = CipherMode.CBC;
    aes.Padding = PaddingMode.PKCS7;
    aes.Key = Encoding.UTF8.GetBytes(UpnKey);
    aes.IV  = Encoding.UTF8.GetBytes(UpnIv);
    using var tr = aes.CreateDecryptor();
    return Encoding.UTF8.GetString(tr.TransformFinalBlock(data, 0, data.Length));
}
```

**Thứ tự 3 field trong JSON — lấy theo ĐO, không theo tên:**

| field | hình dạng | kết quả đo |
|---|---|---|
| `cfNative` | relay của player: `player.upn.one/v4/pl/<cfDomain>/…/master.*.m3u8?k=&kx=` | **200 4/4 lần**, không cần cookie (k nằm sẵn trong query) |
| `source` | host IP in-house (`94.131.217.x`) | **0/4** gần như lúc nào cũng chết — giữ làm dự phòng |
| `cf` | CDN trực tiếp `cf-master.*.txt` | **403 Cloudflare 0/4** |

`pk = {"k":"…","kx":…}` là cookie — **không cần** cho `cfNative`.

**Bẫy:**
- **Referer bắt buộc = host player** (`https://player.upn.one/`), CDN trả 403 nếu
  không có. Đừng gán `referer` của site ta.
- **Relay `/v4/pl/…` chỉ proxy được `.m3u8`, KHÔNG forward segment** (trả `400
  {"message":"Bad request"}`). Segment **bắt buộc** lấy từ CDN domain trong
  `cfNative`: `https://<cfDomain>/v4/<path>/seg-N-f1-v1-a1.woff2?k=..&kx=..`,
  nội dung là fMP4 (`\0\0\x18\x08 moof`), có `EXT-X-MAP:URI="…/init-f1-v1-a1.woff?…"`.
- Master/variant/segment đều là **URL relative** → không tự ghép absolute, Lampa
  tự rewrite (`Core/Middlewares/ProxyAPI.M3u8.cs`).
- CDN `*.gamezonehub.shop` hay 522/504 khi gọi liên tục từ cùng IP → **phải probe
  master trước** (`CurlGetRetry(url, ref, "#EXTM3U", 1, 8)`), trả về cái nào thật
  sự trả `#EXTM3U`.
- **`/api/v1/info?id=`** chỉ metadata, **`/api/v1/folder?id=`** trả 16 byte rác.
  Chỉ `/api/v1/video?id=` mới có payload.
- Cùng công thức cho cả hai host: `stb.strp2p.com` dùng **y hệt** key/IV và
  endpoint (đã xác nhận master 200 end-to-end qua proxy). Nhóm còn: `upn.one`.
- **`streambeast.upn.one` (nút Upnshare trên javhd.today) cùng họ**: API
  **bắt buộc gọi đúng host embed** — verified 2026-10-07:
  `streambeast.upn.one/api/v1/video?id=kcdigr` → hex 5472 ký tự, giải ra
  `cfNative` master; còn `player.upn.one/api/v1/video?id=kcdigr` →
  `{"message":"Video is not available"}`. Code phải dùng `HostOf(iframe)` chứ
  không hardcode `player.upn.one`.

**Đã dùng ở:** JavCt (server US, embed `player.upn.one`, master 720p+1080p);
JavHDToday (server Upnshare, embed `streambeast.upn.one`, probe `#EXTM3U`
qua `cfNative`, rank cuối vì segment CDN hay 522/403).

**Đã dùng ở:** JavCt (server US, embed `player.upn.one`, master 720p+1080p).

**Tái tạo từ bundle** (khi gặp host mới cùng họ): bundle là Vimeo player
(jwplayer + WebCrypto). Hàm sinh key là `Z()`, IV là `J()`, cả hai dùng
`M(s,i) = s.codePointAt(i)` và `k(...c) = String.fromCodePoint(...c)`.
Hạt giống: `M("ᵟ").toString()` = `7511`, rồi `k(10 + q[i])` cho từng ký tự.
Điểm vào (bundle đã làm phẳng, offset trong `usb.plain.js` ~1.000.340 byte):

| offset | nội dung |
|---|---|
| `273900` | class `VT` — `AES-CBC` / `AES-CTR`, `HT()` bỏ PKCS7 |
| `956400` | `Z()` sinh key 16 ký tự, `J()` sinh IV → `H()` = `TextEncoder` |
| `957200` | `oe()`: `importKey("raw", Z(), {name:"AES-CBC"})` → `decrypt(iv: J())` → `W()` = `TextDecoder` |
| `948137` | bảng chuỗi chứa `"/api/v1/video?id="`, `"/api/v1/folder?id="`, `"/gg/"`, `"&kx="`, `"AES-CBC"` |

Hàm tra bảng chuỗi là `x(n)` — nó **xoay bảng**, nên phải dựng bảng trước
(`x(548)`, `x(632)`, `x(701)`, `x(754)`, `x(904)`…). Fixture đã dựng sẵn:
`table.json` (bundle upn.one), `pptable.json` (bundle strp2p) trong
`/data/data/com.termux/files/usr/tmp/opencode/`.
**Nếu key/IV đã biết thì không cần dựng bảng** — chỉ cần biết endpoint + payload
là hex + AES-CBC, giống như đã xác nhận cho cả hai host.

## F3. Bảng tra chuỗi shift-XOR (bundle tự bảo vệ)

Bundle Vimeo/jwplayer hay gom hàng trăm chuỗi vào một mảng, mỗi nơi dùng thì gọi
`x(n)` với `n` đã bị xáo. Cách dựng lại: lấy mảng chuỗi, thử `shift`/`offset`
cho tới khi các chuỗi đã biết (`"AES-CBC"`, `"/api/v1/video?id="`, `"protocol"`)
rơi đúng chỗ. Fixture mẫu: `table.json`, `pptable.json`.

Dấu hiệu nhận biết: mảng `["…","…"]` dài, mọi tham chiếu là `x(123)` /
`O(123)` / `s[123]`, và có số lớn như `349`, `397` nằm **trong SVG path** (đừng
tưởng là hằng số mã hoá — tôi đã mất một vòng vì chỗ này).
