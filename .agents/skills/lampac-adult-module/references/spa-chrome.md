# Site CSR/SPA bắt buộc dùng Chrome (§7)

> Tách từ SKILL.md để giữ ngữ cảnh gọn. Nội dung giữ nguyên bản gốc; luật cứng và nguyên tắc bắt buộc nằm trong SKILL.md. Skill: lampac-adult-module.
>
> API cụ thể (`PlaywrightBrowser`, `Chromium`, `PlaywrightHttp`, config `chromium`, mẫu bắt
> stream/blob, bẫy `page == null`, `keepopen`, danh sách module đang dùng Playwright):
> `references/playwright-chrome.md`.

### 7. Site bắt buộc dùng Chrome (CSR / SPA) — và cách đỡ nặng RAM

Một số site là **CSR** (AlpineJS / Vue / React): HTML tải về **không chứa danh sách**, dữ liệu
về sau từ JS. Khi đó **bắt buộc** phải render bằng trình duyệt, không né được.

**Xác nhận chắc chắn trước khi kết luận "bắt buộc Chrome"** (đừng đoán):

```bash
curl -sL -A "$UA" "https://site/" -o /tmp/h.html
grep -c 'thumbnail group' /tmp/h.html          # số tile
grep -oE '<a[^>]+href="/[^"]*?/vi/[^"]+"' /tmp/h.html | wc -l   # anchor tới video
grep -oE '<template|x-for|x-data' /tmp/h.html | sort | uniq -c
```

- `anchor tới video = 0` + tile nằm trong `<template x-for>` → **CSR, phải dùng Chrome**.
- Nếu HTML thô **có** anchor/script chứa data → ưu tiên HTTP thô, tiết kiệm hơn nhiều.
- Đừng cố dựng lại API của engine gợi ý bên thứ ba (Recombee/Algolia…). Đó là giao thức
  độc quyền, rủi ro và dễ vỡ; cứ dùng Chrome.

**Vấn đề chính: mỗi request tạo browser context mới sẽ nhân RAM.**
Lampac có `NewPageAsync(..., keepopen: bool)`. Với `keepopen: false`, mỗi lần gọi tạo context
mới (cookie jar + cache + tiến trình renderer riêng) → RAM cày lên, máy lag.

Cách xử lý (áp dụng cho mọi route listing/search/category của module đó):

1. **`keepopen: true`** để dùng lại một context. Bonus: cùng cookie ⇒ cùng `user_uuid` ⇒
   cùng kết quả gợi ý ⇒ **cache hit nhiều hơn** (ít phải render lại).
2. **Luôn `page.CloseAsync()` trong `finally`** sau khi lấy xong dữ liệu, để giải phóng renderer.
3. **Serialize bằng `SemaphoreSlim`** các lần render trong cùng context. Nhiều request
   chạy song song sẽ sinh nhiều page cùng lúc và nhân bộ nhớ.

```csharp
static SemaphoreSlim _fetchLock = new SemaphoreSlim(1, 1);

async Task<string> HtmlAsync(string url)
{
    IPage page = null;
    if (!await _fetchLock.WaitAsync(TimeSpan.FromSeconds(30)))
        return null;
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
            WaitUntil = WaitUntilState.DOMContentLoaded
        });
        return await page.ContentAsync();
    }
    catch { return null; }
    finally
    {
        try { await page?.CloseAsync(); } catch { }
        _fetchLock.Release();
    }
}
```

4. **Chờ hydrate nhanh, có điều kiện.** Mặc định poll `2000ms` × 15 lần là quá nặng và
   chậm. Poll `700ms`, dừng sớm khi danh sách **ổn định 3 lần liên tiếp** (số phần tử có
   `href` thật + số phần tử có `title` không đổi). Rút được thời gian chờ mà vẫn an toàn.

5. **Cache + warm-up là chốt chặn quan trọng nhất.** Dùng `InvokeCacheResult` + warm-up
   trang kề bằng `Task.Run` sau khi trả trang hiện tại. Nhờ vậy lướt (flipping) trang
   gần như không tốn thêm Chrome.

**Đo thay vì đoán.** Dùng script đếm số tiến trình Chrome và RSS của tiến trình dotnet:

```bash
pgrep -c chrome                                   # số tiến trình Chrome
awk '/VmRSS/{print int($2/1024)}' /proc/$(pgrep -f 'Core\.dll' | head -1)/status   # MB
```

Kỳ vọng sau khi sửa: gọi lặp lại cùng một trang → thời gian **< 0.01s** (trúng cache) và
RSS **gần như không đổi** sau cả chuỗi home + search + category.

> **⚠️ ĐỪNG test server-side module CSR/Chrome quá 1–2 lần.** Chrome render không ổn định:
> cùng URL lúc 200 lúc **503 `{"msg":"playlists"}`** (SSL `BoringSSL SSL_connect` chập chờn,
> Playwright chưa hydrate, site chặn IP tạm). Đây **không** phải lỗi code — `curl_cffi` cùng
> lúc vẫn 200. Test lặp chỉ tốn thời gian, dễ tưởng code hỏng rồi sửa linh tinh.
> **Bản thân user test trên app là quyết định** (chế độ rảnh `lampac-manual`). Chỉ cần: compile sạch
> + module load + (1 lần may mắn) thấy list có phim. Thấy 503 mà `error CS: 0` → báo user test,
> đừng đào tiếp.
>
> **"Lúc được lúc không" = ĐƯỢC.** Site chậm/rớt kết nối là bình thường. **Mỗi endpoint tối đa 3 lần
> đo, hết vòng là dừng** — kể cả khi fail. Cấm ngủ nguội rồi đo lại, cấm thêm retry/timeout chỉ để
> biến 503 ở terminal thành 200. Quy tắc đầy đủ + bảng xử lý ở `lampac-debug` **§3a**.
>
> **Bẫy phụ khi sửa JS trong `EvaluateAsync` C#:** chuỗi C# thường là `@"..."` (verbatim). Mọi
> dấu `"` trong **comment JS** cũng kết thúc chuỗi → `error CS1003/CS1010`. Comment JS trong
> verbatim string **không được có dấu `"`**. Và `catch (ex)` phải viết `catch (System.Exception ex)`
> (compiler báo `CS0246: không tìm thấy "ex"`).

> Lưu ý: `playwright-core` của DevFetch (`sniff.js`) là công cụ tạm, hardcode
> `/usr/bin/google-chrome` nên hỏng trong native mode. **Đừng** cho module production phụ
> thuộc vào nó; hãy tự quản lý browser trong chính module.
