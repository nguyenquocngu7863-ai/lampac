# F19: 7mmtv.sx (SevenMM) — mvarr, decr_sun, AES

> Tách từ SKILL.md để giữ ngữ cảnh gọn. Nội dung giữ nguyên bản gốc; luật cứng và nguyên tắc bắt buộc nằm trong SKILL.md. Skill: lampac-deobfuscate.

## F19. 7mmtv.sx (`SevenMM`) — `mvarr` + `decr_sun` base-N + AES-128-CBC (SW / SP / VH)

**Nhận diện:** trang detail có JS inline `mvarr['37_1']=[…]`, `mvarr['38_1']=[…]`,
`mvarr['42_1']=[…]` và 4 biến đặt tên dở `hcdeedg252` / `hadeedg252` /
`argdeqweqweqwe` / `hdddedg252`; nạp thêm `assets/js/content_mv_protect_ofb.js`.
Trang detail **không** nhúng iframe trực tiếp — link player bị mã hoá trong `mvarr`.

**Ví dụ thật:** `https://7mmtv.sx/en/censored_content/207016/SMKD-014.html`

**Chuỗi resolve — 3 bước, dùng chung cho cả 3 server:**

1) Detail HTML → `Mvarr(html)` → bảng `{ "37_1"→(ENC,PREFIX), "38_1"→…, "42_1"→… }`;
   `ReadEncVars(html)` → `key` / `xor` / `aesKey` / `aesIv`.
2) `DecrSun(ENC, key, xor)` — base-N split → ra **chuỗi base64**.
3) `DecryptEnc` — base64 → **AES-128-CBC / PKCS7, key + IV là UTF8 16 byte** → ra **token**
   (vd `0dc7tr80try`). URL embed cuối = `PREFIX + token`.

Map `mvarr` key → server: **`37_1` = SW** (StreamHide), **`38_1` = VH** (VidHide),
**`42_1` = SP** (SV3). PREFIX:

| server | PREFIX | ghi chú |
|---|---|---|
| SW | `https://mmsi02.com/e/` | vào tiếp P.A.C.K.E.R (F1) |
| VH | `https://mmvh02.com/v/` | vào tiếp P.A.C.K.E.R (F1); CDN bóp tốc độ |
| SP | `//7mmtv.sx/assets/js/play/play.php?id=` | **protocol-relative** → phải thêm `https:` |

```csharp
// mvarr[ '37_1' ] = [ [ <iframeId>, <ENC>, '<iframe …>', <PREFIX>, … ] ]
// Phim có 5 phần tử, phim có 7 phần tử -> KHÔNG regex bắt cả chuỗi.
// Chỉ lấy 5 nhóm đầu và ĐỊNH VỊ: Groups[3] = ENC, Groups[5] = PREFIX.
public static Dictionary<string, (string enc, string prefix)> Mvarr(string html)
{
    var res = new Dictionary<string, (string, string)>(StringComparer.Ordinal);
    if (string.IsNullOrEmpty(html)) return res;

    foreach (Match m in Regex.Matches(html,
        @"mvarr\['(\d+_\d+)'\]\s*=\s*\[\s*\[\s*'([^']*)'\s*,\s*'([^']*)'\s*,\s*'([^']*)'\s*,\s*'([^']*)'"))
    {
        string k = m.Groups[1].Value;
        if (res.ContainsKey(k)) continue;
        res[k] = (m.Groups[3].Value, m.Groups[5].Value);
    }
    return res;
}

// Tên biến do chính site đặt, ổn định qua các phim. Dùng match CUỐI (LastInt/LastStr)
// vì trang có thể lặp lại tên biến trong script khác.
//   hadeedg252        = 17;                 -> xor của decr_sun
//   hcdeedg252        = 17;                 -> "key" của decr_sun (cơ số chia chuỗi)
//   var argdeqweqweqwe = '687b3731437aa483'; -> AES key (UTF8, 16 byte) — DOI THEO TRANG
//   var hdddedg252     = '22fcd69f8ae5c786'; -> AES IV  (UTF8, 16 byte) — DOI THEO TRANG
public sealed class EncVars
{
    public int key; public int xor; public string aesKey; public string aesIv;

    public bool ok => key > 1 && key <= 36
                   && !string.IsNullOrEmpty(aesKey) && !string.IsNullOrEmpty(aesIv)
                   && (aesKey.Length == 16 || aesKey.Length == 24 || aesKey.Length == 32)
                   && aesIv.Length == 16;
}

public static EncVars ReadEncVars(string html)
{
    var v = new EncVars();
    if (string.IsNullOrEmpty(html)) return v;
    v.key    = LastInt(html, @"hcdeedg252\s*=\s*(\d+)");
    v.xor    = LastInt(html, @"hadeedg252\s*=\s*(\d+)");
    v.aesKey = LastStr(html, @"argdeqweqweqwe\s*=\s*'([^']*)'");
    v.aesIv  = LastStr(html, @"hdddedg252\s*=\s*'([^']*)'");
    return v;
}

static int LastInt(string html, string pattern)
{
    int last = 0;
    foreach (Match m in Regex.Matches(html, pattern))
        if (int.TryParse(m.Groups[1].Value, out int n)) last = n;
    return last;
}

static string LastStr(string html, string pattern)
{
    string last = null;
    foreach (Match m in Regex.Matches(html, pattern)) last = m.Groups[1].Value;
    return last;
}

// Bước 1 — hsdfdg252 trong content_mv_protect_ofb.js:
//   key = key <= 25 ? key : key % 25;
//   sep = String.fromCharCode(key + 97);
//   for each p in enc.split(sep): chr((parseInt(p, key) ^ xor) & 0xff)
//   => chuỗi base64.
public static string DecrSun(string enc, int key, int xor)
{
    if (string.IsNullOrEmpty(enc) || key < 2 || key > 36) return null;

    if (key > 25) key %= 25;
    if (key < 2) return null;

    char sep = (char)(key + 97);
    var sb = new StringBuilder(enc.Length);

    foreach (string p in enc.Split(sep))
    {
        if (string.IsNullOrEmpty(p)) continue;

        // KHONG dung Convert.ToInt32(p, key): .NET chi ho tro base 2/8/10/16,
        // con site dung co so bat ky 2..25 (key doi theo tung phim) -> "Invalid Base.".
        int val = 0;
        foreach (char ch in p)
        {
            int d = ch >= '0' && ch <= '9' ? ch - '0'
                  : ch >= 'a' && ch <= 'z' ? ch - 'a' + 10
                  : ch >= 'A' && ch <= 'Z' ? ch - 'A' + 10 : -1;
            if (d < 0 || d >= key) return null;
            val = val * key + d;
            if (val > 0xffffff) val &= 0xffffff;
        }
        sb.Append((char)((val ^ xor) & 0xff));
    }
    return sb.ToString();
}

// Bước 2+3 — CryptoJS.AES.decrypt(base64, Utf8.parse(aesKey),
//                                   { iv: Utf8.parse(aesIv), padding: Pkcs7 })
// Ten file la "...ofb.js" nhung mode THUC TE la CBC (da verify bang 2 vector, xem bang duoi).
public static string DecryptEnc(string enc, EncVars v)
{
    if (v == null || !v.ok) return null;

    string b64 = DecrSun(enc, v.key, v.xor);
    if (string.IsNullOrEmpty(b64)) return null;

    byte[] data;
    try { data = Convert.FromBase64String(b64); } catch { return null; }
    if (data.Length == 0 || data.Length % 16 != 0) return null;

    try
    {
        using var aes = Aes.Create();
        aes.Mode = CipherMode.CBC;
        aes.Padding = PaddingMode.PKCS7;
        aes.Key = Encoding.UTF8.GetBytes(v.aesKey);
        aes.IV  = Encoding.UTF8.GetBytes(v.aesIv);

        using var dec = aes.CreateDecryptor();
        byte[] plain = dec.TransformFinalBlock(data, 0, data.Length);
        string id = Encoding.UTF8.GetString(plain).Trim();
        return id.Length > 0 ? id : null;
    }
    catch { return null; }
}

// Sau khi co embed URL:
//   SW / VH -> body la P.A.C.K.E.R (F1) -> Unpack -> links={hls3:…} -> Masters()
//   SP      -> KHONG PACKER, body la play.php co mang sources[] (xem duoi)
public static string UnescapeJs(string s)
    => string.IsNullOrEmpty(s) ? s : Regex.Replace(s, @"\\u([0-9a-fA-F]{4})",
                                                 m => ((char)Convert.ToInt32(m.Groups[1].Value, 16)).ToString());

// SP / SV3: play.php tra HTML co SAN danh sach master (khong PACKER, khong can gateway):
//   sources = [ {src: 'https://…m3u8', type: 'application/x-mpegURL', size: 480},
//               {src: 'https://…m3u8', type: 'application/x-mpegURL', size: 720} ];
public static List<(string url, int size)> SpSources(string html)
{
    var res = new List<(string url, int size)>();
    if (string.IsNullOrEmpty(html)) return res;

    foreach (Match m in Regex.Matches(html,
        @"\{\s*src\s*:\s*'(?<u>[^']+?)'\s*,\s*type\s*:\s*'application/x-mpegURL'\s*,\s*size\s*:\s*(?<s>\d+)"))
    {
        string u = UnescapeJs(m.Groups["u"].Value);
        if (string.IsNullOrEmpty(u) || !u.Contains("http")) continue;

        int size = int.TryParse(m.Groups["s"].Value, out int sz) ? sz : 0;
        if (res.Any(x => x.url == u)) continue;
        res.Add((u, size));
    }
    if (res.Count > 1) res.Sort((a, b) => b.size.CompareTo(a.size));   // 720 truoc 480
    return res;
}
```

**Hằng số: đọc từ HTML, KHÔNG hardcode.** Đo 2026-10-17 trên 4 trang: `hcdeedg252` (key
decr_sun) = **17** và `hadeedg252` (xor) = **17**; còn `argdeqweqweqwe` / `hdddedg252`
(aesKey / aesIv, 16 byte ascii) **đổi theo trang**. → cùng một site mà hằng số đã khác nhau
giữa các trang, nên mọi giá trị phải lấy từ chính trang đang xử lý.

AES = **CBC / PKCS7 / UTF8 byte** (đã verify vector `d2.html`: key=xor=17, ak
`687b3731437aa483`, iv `22fcd69f8ae5c786` → `37_1`=`bk5s6zqsx8ul`, `38_1`=`0dc7tr80trym`,
`42_1` = 80 ký tự). PKCS7 qua được `autoPadding` ⇒ **OFB không thể ra kết quả này**.

**Số đo riêng của module 7mmtv** (đủ 4 cặp ak/iv, tốc độ segment từng server, số segment
playlist, số mục mỗi bộ danh mục): `Modules/Adult/SevenMM/README.md`. Không chép sang skill —
đây là số của một site, site đổi là hết đúng.

**Bẫy:**

1. **`Convert.ToInt32(p, key)` là bẫy chết người.** .NET **chỉ** nhận base `2/8/10/16`;
   site dùng base = `key` (đo được **17**) → `Invalid Base.` → `DecrSun` trả null
   → cả SW/VH/SP rỗng. **Triệu chứng đánh lừa:** nhìn như mạng/proxy/403, đi sửa regex với
   Mvarr suốt mà không hết. Fix: tự viết parser base-N + **validate `d < 0 || d >= key` → null**
   (không validate thì base sai vẫn ra ký tự rác, không crash nên càng khó thấy).
2. **`mvarr` không đồng nhất số phần tử** (5 hay 7) → đừng viết regex bắt trọn mảng rồi
   `Split(',')`. Định vị theo **số nhóm cố định** như hàm `Mvarr` ở trên.
3. **PREFIX của SP là `//…` (protocol-relative).** Không thêm `https:` thì `Http.Get()` fail
   và Vidosik báo `"stream_links"` — trông như site chặn, thực ra chỉ là URL sai scheme.
4. **`key` đọc bằng match cuối cùng** (`LastInt`), không phải match đầu: trang có thể lặp
   tên biến trong nhiều `<script>`.
5. **VH buộc `Referer: https://7mmtv.sx/`** (thiếu là 403). CDN chậm thì xử ở client — Bẫy 8.
6. **Spam `curl` vào 7mmtv thì site siết** (TLS drop hàng loạt) → theo **LUẬT CỨNG** đầu file,
   dùng `curl_cffi impersonate="chrome124"`, retry 3–8 lần.
7. **Snippet dạng `CryptoJS.enc.Hex.parse(K1)` + `mode: CryptoJS.mode.OFB` KHÔNG phải đường
   chạy được.** `Hex.parse('687b3731437aa483')` chỉ ra **8 byte** — không phải key AES-128;
   làm theo lối đó sẽ giải ra rác mà **không báo lỗi** (rất dễ tưởng "site đổi thuật toán").
   Đường chạy được đã đo là **UTF8 key + UTF8 IV + CBC/PKCS7** (vector ở bảng trên).
   Gặp lại snippet kiểu OFB/hex thì bỏ qua, đừng đổi code theo nó.
8. **CDN chậm ~20 s/fragment: nút thắt nằm ở hls.js, KHÔNG ở proxy Lampac.**
   hls.js mặc định bỏ fragment ở **20 s** (`fragLoadingTimeOut = 20000`), manifest/level ở
   **10 s**. Segment VH (533–681 KB @ 30–145 KB/s) mất ~4–20 s → **vừa sát** ngưỡng 20 s nên bị
   bỏ giữa chừng, trong khi proxy Lampac (`Core/Middlewares/ProxyAPI.cs`, `CancelAfter(30s)`)
   vẫn còn cho tới 30 s. ⇒ Đừng đi sửa proxy và đừng kết luận "site chậm, để backup" —
   **sai chỗ, mất một vòng**.

   **Fix: patch `Hls.DefaultConfig` ở client** (không cần sửa Core) — đúng cách
   `Modules/GStreamer/plugins/gst.js` đang làm. Chỗ tiêm đã dùng:
   `Modules/LampaWeb/plugins/lampainit.js` — file này luôn được nhồi vào `GET /lampainit.js`,
   và chính response đó chứa danh sách plugin (`sisi.js`) nên chắc chắn client chạy.

   ```js
   var c = Hls.DefaultConfig;
   c.manifestLoadingTimeOut = 60000;
   c.levelLoadingTimeOut    = 60000;
   c.fragLoadingTimeOut     = 120000;
   c.fragLoadingMaxRetry    = 8;
   c.fragLoadingRetryDelay  = 1000;
   ```
   Phải **thử lại bằng `setInterval`** (hls.js có thể nạp sau khi init chạy — xem `gst.js`).
   Verify: `curl -s 127.0.0.1:9118/lampainit.js | grep -c fragLoadingTimeOut` ≥ 1.

**Đã dùng ở:** `Modules/Adult/SevenMM`.

---
