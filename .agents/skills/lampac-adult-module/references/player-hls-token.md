# Player HLS/TS có token hết hạn, Cloudflare (§8)

> Tách từ SKILL.md để giữ ngữ cảnh gọn. Nội dung giữ nguyên bản gốc; luật cứng và nguyên tắc bắt buộc nằm trong SKILL.md. Skill: lampac-adult-module.

### 8. Player: HLS/TS có token hết hạn và bị Cloudflare chặn

Đây là các bẫy thực tế đã gặp, áp dụng khi player không seek được hoặc chết ngay.

**1. Không đưa URL upstream (có token) vào URL trả cho client**

Playlist/segment upstream thường mang token sinh theo thời gian (`Salted__...`, số epoch, hash). Nếu nhúng thẳng vào URL trả về:

- Client giữ URL cũ trong playlist đã tải.
- Khi người dùng tua, player yêu cầu lại đúng URL đó → token đã hết hạn → `403`/`OnError` → player báo lỗi ngay, không đợi load.

Cách đúng: URL client chỉ mang **định danh** (trang detail `uri` + server `q` + chỉ số segment `n`), server tự resolve lại URL upstream khi cần:

```text
/javeng/video?uri=<detail>&q=1            -> 302 /javeng/hls.m3u8?uri=<detail>&q=1
/javeng/hls.m3u8?uri=<detail>&q=1         -> playlist tự sinh, mỗi dòng segment là
                                              /javeng/hls.ts?uri=<detail>&q=1&n=<index>
/javeng/hls.ts?uri=<detail>&q=1&n=<index> -> tự resolve playlist upstream, lấy segment[n]
```

`hybridCache.Set(key, url, cacheTime(10))` để các segment liên tiếp không resolve lại từng lần.

**2. Retry 1 lần khi token hết hạn**

Nếu fetch upstream rỗng (token hết hạn), vô hiệu cache rồi resolve lại đúng một lần thay vì trả lỗi luôn. `IHybridCache` không có `Remove`, nên hạ hiệu lực bằng `Set(key, "", TimeSpan.FromSeconds(-1))`.

**3. Segment phải stream và hỗ trợ Range**

`File(bytes, contentType)` buffer toàn bộ và không có Range nên player tua là lỗi. Phải:

- Forward header `Range` của client xuống upstream.
- Trả `Accept-Ranges: bytes`, `Content-Range` khi upstream trả `206`.
- Copy stream với `CopyToAsync` + `HttpContext.RequestAborted`, không gom về byte array.
- Bắt `OperationCanceledException` khi client đóng kết nối ( tua liên tục) để không nuôi exception.

```csharp
using var resp = await mediaClient.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, HttpContext.RequestAborted);
Response.StatusCode = (int)resp.StatusCode;
Response.ContentType = "video/mp2t";
Response.Headers["Accept-Ranges"] = "bytes";
await using var input = await resp.Content.ReadAsStreamAsync(HttpContext.RequestAborted);
await input.CopyToAsync(Response.Body, HttpContext.RequestAborted);
```

**4. Kiểm tra response để chặn HTML/JSON nhầm lẫn**

Luôn từ chối khi `Content-Type` là `text/*`, `application/json` hoặc chứa `html`; Cloudflare trả trang "Sorry, you have been blocked" với `200`/`403` sẽ bị player nhận nhầm là media. Nếu body bắt đầu bằng `<`/`{`/`[` thì coi như lỗi.

**5. Cloudflare có thể chặn theo header của proxy**

`HostStreamProxy` của Lampac luôn gửi thêm `cache-control: no-cache` (từ `Http.defaultFullHeaders`). Nhiều CDN HLS trả `403` khi thấy header này, dù cùng URL gọi tay bằng UA trình duyệt thì `200`. Khi đó **không dùng `HostStreamProxy`**: tự phục vụ playlist/segment bằng `HttpClient` riêng, chỉ gửi `User-Agent`, `Referer`, `Accept`, `Range`.

Cách xác nhận nhanh: gọi thẳng URL upstream bằng `curl` với từng header riệng lẻ, header nào làm rơi `200 → 403` chính là thủ phạm.

**6. Cloudflare chặn mọi fetch thường (curl/jina/HttpClient đều 403) → Playwright (Chromium)**

Một số site (surrit.com, fourhoi.com, …) chặn **mọi** fetch thường: `curl` 403, `jina` 403, `HttpClient` 403, `curl_cffi impersonate="chrome124"` vẫn 403. Chỉ trình duyệt thật (Chromium headless) đi qua được. Pattern này copy từ Manko Server 3 (surrit.com):

**⚠️ Phân biệt 2 tầng:**
| Tầng | Dùng | Skill |
|------|------|-------|
| Fetch HTML/JS (trang, script) | Playwright (Chromium) | **`lampac-adult-module`** |
| **Giải mã nguồn phim** (eval(p,a,c,k,e,d), AES, payload hex) | Công thức giải mã | **`lampac-deobfuscate`** |

Khi site có `eval(function(p,a,c,k,e,d){...})` che m3u8 → **load skill `lampac-deobfuscate`** để giải mã. Skill này chỉ dùng để fetch HTML/JS, rồi lấy m3u8 đã giải mã từ skill kia.

**Dấu hiệu nhận biết:**
- `curl` / `curl_cffi` / `jina` / `HttpClient` đều trả 403 với URL stream (m3u8, segment)
- Site chỉ mở được bằng trình duyệt thật (F12 → thấy player hoạt động)

**Pattern Playwright bypass (thay curl/jina/HttpClient):**

```csharp
// 1. using cần thiết
using Microsoft.Playwright;
using Shared.PlaywrightCore;
using System.Linq;  // ToArray()

// 2. Fetch m3u8 (text) qua Playwright
static async Task<string> FetchM3u8Async(string url)
{
    using var browser = new PlaywrightBrowser();
    var page = await browser.NewPageAsync("Mod", new Dictionary<string, string>
    {
        ["User-Agent"] = ModTo.ChromeUA,
        ["Referer"] = "https://site.com/"
    }, keepopen: true);
    if (page == null) return null;
    var resp = await page.GotoAsync(url, new PageGotoOptions
    {
        Timeout = 25000,
        WaitUntil = WaitUntilState.DOMContentLoaded
    });
    if (resp == null || !resp.Ok) return null;
    // Dùng evaluate fetch API — KHÔNG dùng page.ContentAsync() (trả HTML serialization)
    return await page.EvaluateAsync<string>(@"async (url) => {
        const resp = await fetch(url);
        return await resp.text();
    }", url);
}

// 3. Fetch segment binary qua Playwright
static async Task<byte[]> FetchSegmentAsync(string url)
{
    using var browser = new PlaywrightBrowser();
    var page = await browser.NewPageAsync("Mod", new Dictionary<string, string>
    {
        ["User-Agent"] = ModTo.ChromeUA,
        ["Referer"] = "https://site.com/"
    }, keepopen: true);
    if (page == null) return null;
    await page.GotoAsync(url, new PageGotoOptions
    {
        Timeout = 25000,
        WaitUntil = WaitUntilState.DOMContentLoaded
    });
    var bytes = await page.EvaluateAsync<byte[]>(@"async (url) => {
        const resp = await fetch(url);
        const buf = await resp.arrayBuffer();
        return Array.from(new Uint8Array(buf));
    }", url);
    return bytes?.ToArray() ?? Array.Empty<byte>();
}
```

**ProxyOverride pattern (rewrite URL về /proxy/ tránh CF thấy proxy):**

```csharp
// ModInit.cs — đăng ký event
EventListener.ProxyApiOverride += ProxyOverride;

static async Task<bool> ProxyOverride(EventProxyApiOverride e)
{
    string uri = e?.decryptLink?.uri;
    if (string.IsNullOrEmpty(uri) || !uri.Contains("cf-site.com"))
        return true;

    string host = CoreInit.Host(e.httpContext);

    if (uri.Contains(".m3u8"))
    {
        string m3u = await FetchM3u8Async(uri);
        if (string.IsNullOrEmpty(m3u) || !m3u.Contains("#EXTM3U"))
        {
            e.httpContext.Response.StatusCode = 502;
            await e.httpContext.Response.WriteAsync("master playlist fetch failed");
            return false;
        }
        var baseUri = new Uri(uri);
        var sb = new StringBuilder();
        foreach (string raw in m3u.Split('\n'))
        {
            string t = raw.Trim();
            if (string.IsNullOrEmpty(t) || t.StartsWith("#")) { sb.AppendLine(raw.TrimEnd('\r')); continue; }
            string abs = t;
            if (Uri.TryCreate(baseUri, t, out var a)) abs = a.ToString();
            sb.AppendLine(ProxyLink.Encrypt(abs.AsSpan(), e.decryptLink, prefix: [host, "/proxy/"]));
        }
        e.httpContext.Response.ContentType = "application/vnd.apple.mpegurl";
        await e.httpContext.Response.WriteAsync(sb.ToString(), Encoding.UTF8);
        return false;
    }
    else
    {
        byte[] data = await FetchSegmentAsync(uri);
        if (data == null || data.Length == 0)
        {
            e.httpContext.Response.StatusCode = 502;
            await e.httpContext.Response.WriteAsync("segment fetch failed");
            return false;
        }
        e.httpContext.Response.ContentType = "video/mp2t";
        await e.httpContext.Response.Body.WriteAsync(data);
        return false;
    }
}
```

**Bypass VerifyLinkAsync (HttpClient verify fail với CF):**

```csharp
// Controller.cs — trong Video()
bool isCF = label.Contains("Server X");  // tên server CF
if (isCF)
{
    // Bypass verify, redirect thẳng qua /proxy/ (ProxyOverride xử lý)
    return Redirect(HostStreamProxy(link, httpHeaders(init, headers)));
}
string vua = isHelvid ? ModTo.HelvidUA : null;
if (await VerifyLinkAsync(link, referer, cookie, vua))
{
    return Redirect(HostStreamProxy(link, httpHeaders(init, headers)));
}
```

**Resolve pattern (m3u8 trực tiếp vs trang HTML có packer):**

| URL | Resolve | Ghi chú |
|-----|---------|---------|
| m3u8 trực tiếp | `return url + "\n" + referer;` | MissAV `missav_video` → surrit m3u8 |
| Trang HTML có `eval(p,a,c,k,e,d)` | Fetch HTML → `DecodePack()` → `StreamUrls()` | MissAV page → surrit m3u8 packed |

**Lưu ý quan trọng:**
- `missav_video` của surrit là **m3u8 trực tiếp** — không cần Packer decoder
- Packer decoder chỉ cần khi URL là **trang HTML** chứa `eval(function(p,a,c,k,e,d){...})`
- `page.ContentAsync()` cho m3u8 trả HTML serialization (sai) → dùng `EvaluateAsync` với fetch API
- `keepopen: true` + `SemaphoreSlim` để tránh nhân RAM (xem §7)
- `catch` luôn `return true` (fallback về pipeline mặc định) để không treo request
