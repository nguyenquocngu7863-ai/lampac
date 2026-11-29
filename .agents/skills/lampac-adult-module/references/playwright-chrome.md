# Playwright + Chrome trong Lampac — khảo sát module & cách dùng

> File này trả lời 2 câu: (1) **module nào đang dùng Playwright** (mở ra đọc mẫu), (2) **dùng
> Playwright/Chromium đúng cách** trong repo `lampac-clean` (API thật, config thật, số đo thật
> trên Termux). Phần "khi nào buộc phải dùng Chrome + đỡ nặng RAM" nằm ở `spa-chrome.md`.

## 0. Chọn tầng nào (theo thứ tự rẻ → đắt)

| Cần gì | Dùng | Ghi chú |
|---|---|---|
| HTML/JSON tĩnh, site không chặn TLS | `httpHydra` / `Http.GetSpan` | Rẻ nhất, luôn thử trước |
| Site chặn Cloudflare/TLS nhưng **body vẫn là HTML** | `PlaywrightHttp.GetSpan` | Nhanh hơn render, ~1–3 s |
| HTML rỗng, dữ liệu do JS dựng (CSR/SPA) | `PlaywrightBrowser` + `GotoAsync` + đọc DOM | Nặng nhất |
| Link stream ẩn sau player/JS | `PlaywrightBrowser` + bắt network (`page.Request`) hoặc `EvaluateAsync` | Xem mẫu §5 |
| Cần body thật của 1 response (kể cả blob/MSE) | CDP qua `page.Context.NewCDPSessionAsync(page)` | Đã dùng trong `PlaywrightHttp.GetReaderAsync` |

**Luật:** HTTP thô trước, Playwright sau. Module nào cũng nên có đường `rch/httpHydra` để
`priorityBrowser=http` còn thoát được khi Chrome chết (`Spankbang`, `BongaCams`, `Runetki`).

## 1. Module nào đang dùng Playwright (khảo sát 2026-10-26)

Đếm bằng `grep -rl "PlaywrightBrowser\|PlaywrightHttp" Modules/<nhóm>/*/`.

### Adult (13 module)

| Module | Cách dùng | Việc dùng để làm gì |
|---|---|---|
| `MissAV` | browser | Site AlpineJS CSR, grid chỉ có sau khi Recombee trả về → render Chrome rồi đọc DOM |
| `HeoVl` | browser | `page.Response` + `EvaluateAsync` để lấy link player |
| `SupJav` | browser | Player VOE/VAS: `jwplayer('a').getPlaylist()` + bắt `.m3u8/.mp4` |
| `JavGuru` | browser | Port `VoSourceAsync` (VOE) — dùng chung công thức với SupJav |
| `JavSub` | browser | Bắt response/`EvaluateAsync` cho player |
| `SexDep` | browser | Render trang (2 chỗ tạo `PlaywrightBrowser`) |
| `SevenMM` | browser | Render/parse trang cần JS |
| `TopGai` | browser | `p.Response` để bắt media |
| `VNsexTop1` | browser | `p.Response` để bắt media |
| `Viet69kz` | browser | Render trang (biến `browser` dùng `using var`) |
| `BongaCams`, `Runetki` | `PlaywrightHttp` | Webcam: HTML qua Chrome để vượt CF; `ModInit` tự tắt module khi `PlaywrightBrowser.Status == disabled` |
| `Spankbang` | `PlaywrightHttp` | Chặn CF theo TLS → `GetSpan` lấy HTML |

### Ngoài Adult (mẫu tham khảo rất tốt)

| Nhóm | Module | Điểm đáng đọc |
|---|---|---|
| OnlineENG | `AutoEmbed`, `HydraFlix`, `MovPI`, `PlayEmbed`, `SmashyStream`, `TwoEmbed`, `VidFast`, `VidLink`, `VidSrc` | Mẫu "mở embed → `SetFailedUrl` + `WaitPageResult` → trả m3u8" |
| OnlineRUS | `Mirage`, `Phantom`, `Spectre`, `Vibix`, `VideoDB`, `Videoseed`, `Kinogo`, `Kinobase`, `PizdatoeHD`, `Zetflix`, `FanCDN` | `RouteAsync` chặn quảng cáo, `WaitForResponseAsync`, `Chromium.Status` ở `ModInit` |
| NextHUB | `Controllers/ViewController`, `ListController` | `AddInitScriptAsync` + `RouteAsync("**/*")` + `ClearContinueAsync` (xử lý `cf_clearance`) |
| Khác | `Catalog`, `Music/Z3Fm`, `OnlineAnime/MoonAnime`, `Proxy/Corseu`, `WebLog` | Dùng lẻ từng chỗ |

## 2. API thật trong repo

Namespace `Shared.PlaywrightCore`:

```csharp
new Shared.PlaywrightCore.PlaywrightBrowser(string priorityBrowser = null)   // "firefox" | null
  .Status                 // PlaywrightStatus.disabled | headless | NoHeadless (static)
  .NewPageAsync(plugin, headers = null, proxy = default, keepopen = true,
                imitationHuman = false, deferredDispose = false) -> Task<IPage>
  .SetFailedUrl(url)      // URL này fail => completionSource set null (dừng chờ)
  .WaitPageResult(seconds = 10) -> Task<string>
  .SetPageResult(val)     // tự set kết quả khi bắt được link trong event
  .ClearContinueAsync(route, page)   // xoá cf_clearance rồi route.ContinueAsync()
  .WaitForAnySelectorAsync(page, params string[] selectors)
  .IsCompleted / .completionSource
  .Dispose()              // QUAN TRỌNG: luôn `using`
```

`Shared.PlaywrightCore.Chromium` (static, dùng chung 1 browser cho cả app):

```csharp
Chromium.Status            // PlaywrightStatus — dùng ở ModInit để tự tắt module
Chromium.playwright / baseContextOptions
Chromium.stats_ping        // (time, status, ex) — trang /api/chromium/ping tự ping mỗi phút
Chromium.stats_keepopen / stats_newcontext / ContextsCount
Chromium.CreateAsync()     // gọi lúc app start (Core), không gọi trong module
Chromium.CronStart(), FullDispose()
```

`Shared.Services.HTTP.PlaywrightHttp` (static, "HTTP bằng Chrome"):

```csharp
PlaywrightHttp.Get(init, url, headers, proxy, cookies) -> Task<string>
PlaywrightHttp.GetSpan(init.plugin, init.cors(url, headers, requestInfo), span => { ... }, headers, proxy_data)
PlaywrightHttp.GetReaderAsync(plugin, url, Action<ReadOnlySpan<byte>> chunk, headers, proxy, cookies, timeout = 10_000)
```

- `Get` mở `view-source:<url>` với `WaitUntil=Commit`, timeout 10 s → lấy **HTML thô** (không chạy JS).
- `GetReaderAsync` là **CDP `Fetch` domain**: `Fetch.requestPaused` → `Fetch.takeResponseBodyAsStream`
  → đọc stream 32 KB/chunk, bỏ 3xx, fail nếu status ngoài 200–299. Đây là mẫu chuẩn để lấy
  **body thật** của một response (kể cả khi response là media/blob URL).
- Callback dạng `Action<ReadOnlySpan<...>>` nên **không được `await` bên trong**; muốn async thì
  copy ra rồi xử lý sau.

`PlaywrightStatus` (`Shared/PlaywrightCore/PlaywrightBase.cs`): `disabled`, `headless`, `NoHeadless`.

## 3. Config `chromium` trong `init.conf`

```json
"chromium": {
  "enable": true,
  "Headless": true,
  "executablePath": "/data/data/com.termux/files/home/lampac-native/chrome/chrome-run.sh",
  "Args": ["--no-sandbox", "--disable-setuid-sandbox", "--disable-dev-shm-usage", "--disable-gpu"],
  "context": { "keepopen": false, "keepalive": 20, "min": 0, "max": 1 }
}
```

Fields (`Shared/Models/AppConf/PuppeteerConf.cs`): `enable`, `Headless`, `DEV`, `consoleLog`,
`Devtools`, `executablePath`, `Args`, `NODE_OPTIONS`, `context{keepopen,keepalive,min,max}`.
Mặc định trong `CoreInit.cs`: `keepopen=true, keepalive=20, min=0, max=4`.

> **Bẫy `keepopen`:** tham số `keepopen:true` ở `NewPageAsync` **chỉ có tác dụng khi
> `init.conf:chromium.context.keepopen = true`**. Nếu global `false` (máy này đang `false`), mỗi
> request vẫn tạo context mới → RAM tăng, mất cookie. Muốn dùng lại context thì bật global.

## 4. Termux/Android — Chrome native

- Binary: `~/lampac-native/chrome/` (Chromium v155), chạy qua wrapper `chrome-run.sh`
  (set `LD_PRELOAD=libseccomp-shim.so` + `LD_LIBRARY_PATH` glibc + libs proot Ubuntu, rồi `exec chrome`).
  **Không** trỏ `executablePath` vào `/usr/bin/google-chrome` (không có trong native mode).
- Log lúc start phải thấy:

  ```
  Chromium: Initialization
  Chromium: CreateAsync
  Chromium: LaunchAsync
  Chromium: v155.x / headless / True
  ```

  Thiếu `LaunchAsync` = chưa có Chrome/đường dẫn sai → mọi module Playwright trả rỗng mà **không**
  báo lỗi rõ ràng.
- `headless:true` vẫn là Chrome thật; `Headless:false` chỉ dùng khi debug (cần display).
- Ping sức khoẻ: `curl -s "http://127.0.0.1:9118/api/chromium/ping"` (Core tự ping mỗi phút,
  kết quả ở `Chromium.stats_ping`; browser chết → tự relaunch, có cooldown 8 s).

**Số đo trên máy này (2026-10-26, Chrome đang chạy nền):** 10 process chrome ≈ **1.09 GB RSS**;
`dotnet` (Core) ≈ 486 MB; `MissAV` (module render 100% bằng Chrome) cold **4.5 s**, gọi lại **25 ms**
(khoá cache). ⇒ Đừng để nhiều module cùng render Chrome song song.

Đo lại bất cứ lúc nào:

```bash
pgrep -c -f chrome
for p in $(pgrep -f chrome); do awk '/VmRSS/{print int($2/1024)}' /proc/$p/status; done | awk '{s+=$1} END{print s" MB"}'
awk '/VmRSS/{print int($2/1024)" MB dotnet"}' /proc/$(pgrep -f "[C]ore.dll" | head -1)/status
```

## 5. Mẫu code (copy từ module đang chạy)

### 5.1 Render HTML (CSR) — có lock + `finally` đóng page

```csharp
static SemaphoreSlim _lock = new SemaphoreSlim(1, 1);

async Task<string> HtmlAsync(string url)
{
    if (!await _lock.WaitAsync(TimeSpan.FromSeconds(30))) return null;
    IPage page = null;
    try
    {
        using var browser = new Shared.PlaywrightCore.PlaywrightBrowser();
        page = await browser.NewPageAsync("Mod", new Dictionary<string, string>
        {
            ["User-Agent"] = ModTo.ChromeUA,
            ["Referer"] = ModTo.SiteHost + "/"
        }, keepopen: true);

        if (page == null) return null;

        await page.GotoAsync(url, new PageGotoOptions
        {
            Timeout = 20000,
            WaitUntil = WaitUntilState.DOMContentLoaded   // KHÔNG dùng NetworkIdle (treo vì ads)
        });
        return await page.ContentAsync();
    }
    catch { return null; }
    finally { try { await page?.CloseAsync(); } catch { } _lock.Release(); }
}
```

### 5.2 Bắt link stream bằng event `Request` (SupJav — VOE/VAS)

```csharp
string got = null;
page.Request += (_, req) =>
{
    string u = req.Url;
    if (got != null) return;
    bool media = u.Contains(".m3u8") || u.Contains(".mp4");
    bool ad = u.Contains("ads") || u.Contains("ima3.js");
    if (media && !ad) got = u;
};
await page.GotoAsync(pageUrl, new PageGotoOptions { Timeout = 12000, WaitUntil = WaitUntilState.DOMContentLoaded });

// Player chỉ gắn playlist SAU khi player init -> poll, đừng ngủ 1 cục
for (int i = 0; i < 25 && got == null; i++)
{
    string file = await page.EvaluateAsync<string>(@"() => {
        try { var p = jwplayer('a'); var pl = p.getPlaylist(); return pl[0].sources[0].file; }
        catch (e) { return null; }
    }");
    if (!string.IsNullOrEmpty(file)) { got = file; break; }
    await Task.Delay(800);
}
```

### 5.3 Chờ response cụ thể (embed → m3u8) — mẫu OnlineENG

```csharp
using var browser = new PlaywrightBrowser();
var page = await browser.NewPageAsync("Mod", headers);
browser.SetFailedUrl("https://host/loi");          // request fail => WaitPageResult trả null ngay
page.Response += (_, resp) =>
{
    if (resp.Url.Contains(".m3u8") && !resp.Url.Contains("ads"))
        browser.SetPageResult(resp.Url);
};
await page.GotoAsync(embedUrl, new PageGotoOptions { Timeout = 15000, WaitUntil = WaitUntilState.DOMContentLoaded });
string m3u8 = await browser.WaitPageResult(20);     // null = timeout, KHÔNG ném exception
```

### 5.4 Chặn rác trước khi load (`RouteAsync`) — giảm RAM/thời gian

```csharp
await page.RouteAsync("**/*", async route =>
{
    string u = route.Request.Url;
    if (u.Contains(".png") || u.Contains(".jpg") || u.Contains(".woff") ||
        u.Contains("googletagmanager") || u.Contains("doubleclick"))
        await route.AbortAsync();
    else
        await route.ContinueAsync();
});
```

Chỉ chặn ảnh/font/analytics. **Đừng chặn `*.js`/`xhr`** của chính site — mất dữ liệu.

### 5.5 HTML thô qua Chrome (vượt CF, không render) — `PlaywrightHttp`

```csharp
if (rch?.enable == true || init.priorityBrowser == "http")
{
    await httpHydra.GetSpan(url, span => playlists = ModTo.Playlist("mod/vidosik", span));
}
else
{
    var headers = httpHeaders(init);
    await PlaywrightHttp.GetSpan(init.plugin, init.cors(url, headers, requestInfo), span =>
    {
        playlists = ModTo.Playlist("mod/vidosik", span);
    }, headers, proxy_data);
}
```

### 5.6 Đọc body thật của 1 response bằng CDP (nền tảng cho blob/MSE)

```csharp
var cdp = await page.Context.NewCDPSessionAsync(page);
await cdp.SendAsync("Fetch.enable", new Dictionary<string, object>
{
    ["patterns"] = new[] { new Dictionary<string, object> { ["urlPattern"] = "*", ["requestStage"] = "Response" } }
});
cdp.Event("Fetch.requestPaused").OnEvent += async (_, ev) =>
{
    var root = ev.Value;
    string requestId = root.GetProperty("requestId").GetString();
    int status = root.TryGetProperty("responseStatusCode", out var s) ? s.GetInt32() : 0;
    if (status < 200 || status >= 300)
    {
        await cdp.SendAsync("Fetch.failRequest", new() { ["requestId"] = requestId, ["errorReason"] = "Aborted" });
        return;
    }
    var stream = (await cdp.SendAsync("Fetch.takeResponseBodyAsStream", new() { ["requestId"] = requestId }))
                    .Value.GetProperty("stream").GetString();
    // đọc stream bằng IO.ReadAsync(stream, len) — xem PlaywrightHttp.GetReaderAsync
    await cdp.SendAsync("Fetch.continueRequest", new() { ["requestId"] = requestId });
};
```

Đây chính là cách `PlaywrightHttp.GetReaderAsync` hoạt động (timeout 10 s, 32 KB/chunk).

## 6. Blob / MSE (SHG, hgcloud, audinifer…) — hướng làm, chưa có module nào trong repo

Chrome phát video qua `blob:` + `MediaSource`, **không có URL tải được**. Hai cách, ưu tiên (A):

**A. Bắt segment ngay trên network (dễ và bền hơn).** `blob:` chỉ là vỏ; segment vẫn đi qua
network (`.mp4/.m4s/.ts`, thường có `Range`). Gắn `page.Request`/`page.Response` lọc
`resourceType == "media"` hoặc `url` chứa `.m4s/.mp4?` là lấy được playlist/segment gốc, rồi
proxy qua `/mod/seg?u=` như HLS thường. Đã đủ cho đa số host.

**B. Hook `SourceBuffer` để lấy bytes đã append** (khi host mã hoá/nhúng trong JS):

```csharp
await page.AddInitScriptAsync(@"
(() => {
  const orig = SourceBuffer.prototype.appendBuffer;
  SourceBuffer.prototype.appendBuffer = function (buf) {
    try {
      const b = new Uint8Array(buf.buffer || buf, buf.byteOffset || 0, buf.byteLength);
      let s = ''; for (let i = 0; i < Math.min(b.length, 512); i++) s += String.fromCharCode(b[i]);
      window.__mse = window.__mse || []; window.__mse.push(btoa(s));
    } catch (e) {}
    return orig.call(this, buf);
  };
  const add = MediaSource.prototype.addSourceBuffer;
  MediaSource.prototype.addSourceBuffer = function (mime) { window.__mseMime = mime; return add.call(this, mime); };
})();
");
// sau khi player chạy: await page.EvaluateAsync<string>("() => JSON.stringify(window.__mseMime || null)")
```

Lưu ý thật: fragment của MSE **không phải file phát được ngay** (thiếu init segment `ftyp/moov`,
thiếu timeline) → chỉ dùng để **nhận dạng codec/host**, không ghép thành mp4 trừ khi host phát
fMP4 đầy đủ. Vì vậy (A) luôn là lựa chọn đầu.

## 7. Bẫy thường gặp (đã dính thật trong repo)

1. **`page == null`**: browser chết/OOM/không có Chrome. `NewPageAsync` trả `null` chứ không ném.
   Thiếu check này → `NullReferenceException` ở `GotoAsync`, log chỉ có 500.
2. **`Target page, context or browser has been closed`**: process Chrome bị OOM kill. `Chromium`
   đã tự relaunch (`TryRelaunchAsync`, cooldown 8 s) nhưng module vẫn phải coi page là "dùng 1 lần".
3. **`WaitUntilState.NetworkIdle` treo**: site có ads/long-poll → luôn dùng `DOMContentLoaded`
   (hoặc `Commit` khi chỉ cần HTML thô như `PlaywrightHttp.Get`).
4. **Popup/download tự đóng**: `Chromium.NewPageAsync` đã gắn `Popup`/`Download` handler
   (`CloseAsync`/`CancelAsync`). Đừng tự gắn lại kiểu khác.
5. **`cf_clearance` cũ làm site trả challenge mãi**: dùng `ClearContinueAsync(route, page)` trong
   `RouteAsync` (xem NextHUB) thay vì xoá cả cookie jar.
6. **JS trong `@"..."` (verbatim)**: mọi `"` trong **comment JS** cũng kết thúc chuỗi → `CS1003/CS1010`.
   Comment JS không được có `"`; `catch` phải là `catch (System.Exception ex)`.
7. **Quên `using`/`Dispose`**: mỗi `new PlaywrightBrowser()` giữ 1 context tới khi dispose →
   RAM cộng dồn. Luôn `using var browser = ...` + `page.CloseAsync()` trong `finally`.
8. **Mở nhiều page song song**: serialize bằng `SemaphoreSlim` (1,1); lock riêng cho taxonomy/menu
   để route xem phim không phải chờ (MissAV tách `_pageFetchLock` và `_taxLock`).
9. **Module không tự tắt khi Chrome disabled**: thêm vào `ModInit`:
   `if (Chromium.Status == PlaywrightStatus.disabled) return new();` (mẫu `Spectre`, `Phantom`,
   `Mirage`, `BongaCams`, `Runetki`).
10. **Test lặp module Chrome**: tối đa 2–3 lần/endpoint. Cùng URL lúc 200 lúc 503 là chuyện của
    site/Chrome, không phải code (xem `spa-chrome.md` + `lampac-debug` §3a).

## 8. Checklist khi thêm Playwright vào module

- [ ] Đã chứng minh HTTP thô **không** lấy được (HTML rỗng/`<template x-for>`/Just a moment).
- [ ] Có đường `priorityBrowser == "http"` / `rch` để fallback.
- [ ] `using` browser + `page.CloseAsync()` trong `finally` + `SemaphoreSlim`.
- [ ] Timeout tường minh (`Goto 15–20 s`, `WaitPageResult 10–20 s`), không để mặc định 30 s.
- [ ] `ModInit` tự disable khi `Chromium.Status == disabled`.
- [ ] Không log/không trả link `blob:` ra Lampa (Lampa không phát được `blob:`).
- [ ] Đo lại: endpoint trả list có item, `pgrep -c -f chrome` không tăng dần sau vài request.

## 9. Thang leo khi site chặn fetch (đo 2026-11-28, sweep 503)

Thử **theo thứ tự**, đừng nhảy thẳng lên Chrome:

1. `httpHydra`/`Http.Get` trực tiếp.
2. **Worker relay** (`XNHAU_RELAY` + env riêng, xem `JavtifulTo.Relay()`): xử lý được
   *TLS fingerprint của .NET* khi `curl_cffi` vẫn 200. Thêm host: `python3
   Tools/cf-relay/deploy.py --add <host>`; KHÔNG dùng khi host đã chặn cả curl_cffi.
3. `PlaywrightHttp.GetSpan(...)` = Chromium nhưng `view-source:` (không chạy JS) → chỉ dùng
   cho trang **SSR** (list PubJav, list 123av...).
4. `new PlaywrightBrowser()` + `GotoAsync(WaitUntil=DOMContentLoaded)` + `WaitForTimeoutAsync` +
   `ContentAsync()` → DOM thật, dùng khi cần thứ do JS sinh (stream xhamster/eporner).

Giới hạn đã đo:
- Relay Cloudflare **không** giải được host có `error code: 1107` (pubjav), cloak XOR
  (eporner trả trang chuyển hướng 369 B), hoặc origin trả 404/503 cho path detail
  (123av, xhamster `/videos/...`).
- `view-source` không bao giờ thấy `<link rel=preload>`/m3u8 do JS chèn → đừng kết luận
  "site không có stream" khi mới thử bước 3.
- Headless vẫn có thể bị cloak (eporner: một số video detail trả trang rỗng) → lỗi theo
  *từng video*, không phải code hỏng; ghi rõ trong README thay vì sửa vòng vo.
- Index 503 lặp lại sau khi sửa thường là **cache lỗi** (`InvokeCacheResult` 10–20 phút),
  không phải fix chưa ăn: thử `?pg=2` (key khác) trước khi kết luận.

## 10. Token ký theo IP máy gọi (đo 2026-11-28, av01)

Site ký `access_token` JWT kèm claim `ip` = **IP của máy thực hiện request playlist**.
Nếu lấy playlist qua worker relay → claim là IPv6 của Cloudflare worker → segment trả
`403 Access Denied: IP Validation Failed`, dù URL đúng và còn hạn.

- Cách nhận biết: decode payload JWT (`base64url` phần giữa) xem `ip`.
- Cách sửa: request sinh token phải đi từ **cùng IP với lúc tải segment** (proxy của Lampac
  dùng IP nhà) → `new PlaywrightBrowser()` + `GotoAsync` rồi `response.TextAsync()` (JSON API
  đọc được body thô, không cần `view-source`), fallback HTTP trực tiếp, relay chỉ là cuối.
- Đừng dùng `PlaywrightHttp.GetSpan` cho JSON: nó đi `view-source:` và trả `null`.
