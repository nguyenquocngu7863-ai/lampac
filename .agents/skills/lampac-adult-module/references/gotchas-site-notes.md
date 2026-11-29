# Bẫy Lampac và ghi chú site cụ thể (§11d, 14, 15–15d)

> Tách từ SKILL.md để giữ ngữ cảnh gọn. Nội dung giữ nguyên bản gốc; luật cứng và nguyên tắc bắt buộc nằm trong SKILL.md. Skill: lampac-adult-module.

## Mục lục

  - **11d. WordPress: trang TÌM KIẾM thường KHÔNG có wrapper của trang list** — L16
  - **14. Bẫy Lampac: `httpHeaders(init)` trả NULL, và proxy 302 là bình thường** — L52
  - **15. Ghi chú site cụ thể — chỉ phần quy trình, công thức đã tách** — L103
  - **15b. BẪY FORM `<select>`: filter/sort chỉ chạy khi gửi ĐỦ mọi tham số** — L143
  - **15c. VidFast — đã gác, xem skill `lampac-deobfuscate` (F8)** — L171
  - **15d. Đợt fix 2026-09-30 — site đổi host, fetch race, menu nền, link bẩn** — L178

---

### 11d. WordPress: trang TÌM KIẾM thường KHÔNG có wrapper của trang list

Đây là lỗi âm thầm kinh điển — parser vẫn trả về danh sách (nên tưởng còn
"chạy được"), nhưng là **nhầm mục tiêu**:

- Trang chủ / category: `<div class="videos-list">…<article …></div>` + phân trang
  trong `class="pagination"`.
- Trang `/?s=query`: kết quả nằm ngay sau `<!-- .page-header -->`, trong một
  `<div>` **trần** — không `videos-list`, không `pagination`. Nhưng theme vẫn có
  `videos-list` ở **widget sidebar** ("New Release"), và nó nằm *sau* kết quả
  trong document order.

→ Parser neo vào `videos-list` sẽ cắt từ widget và trả về nhầm phim mới nhất.
User báo "tìm không ra" thì **đừng đoán là rỗng** — hãy in ra tên thật của
`list` để thấy nó là nhầm (cache cũ còn làm nên còn tệ hơn: trả về đúng 8 phim
widget với tốc độ `t=0.004s`).

Sửa đúng: `start = min(videos-list, data-video-id đầu tiên)`, rồi **lùi về đầu
thẻ `<article>`** — `data-video-id` nằm *giữa* thẻ, cắt từ đó sẽ cắt mất chính
thẻ mở và regex `<article[^>]*data-video-id=` không bao giờ khớp (offline test
bắt được: 1 kết quả mong muốn → 0 item). Điều kiện chính xác cho bước lùi: chỉ
lùi khi `html.IndexOf('>', art) > start`, tức là chưa đóng thẻ nào giữa `art` và
`start`. Dừng ở `id="sidebar"` trước khi tới `class="pagination` — trang search
không có phân trang nên `class="pagination` không tồn tại, chỉ còn sidebar làm
ranh giới.

**Test search bằng fixture offline trước khi deploy.** Tải 1 HTML search thật,
chạy lại đúng logic `ListHtml` + `Playlist` bằng Python, đối chiếu 3 file
(search / list / detail). Nhanh, không tốn request, không dính rate-limit.

**Cache hai tầng — xoá cả hai khi test lại.** `InvokeCacheResult` ghi ra
`~/lampac-run/cache/static` và `cache/fdb` **và** giữ trong RAM. Xoá thư mục
thôi không đủ nếu process chưa restart: response vẫn `t=0.004s`. Dấu hiệu
cache: `time_total` < 0.01s.


### 14. Bẫy Lampac: `httpHeaders(init)` trả NULL, và proxy 302 là bình thường

**(a) `httpHeaders(init)` có thể NULL.** `BaseSettings.headers` chỉ được
set qua property `headers` (JSON), **không** suy ra từ `headers_stream`.
Module chỉ set `headers_stream` ⇒ `httpHeaders(init)` trả `null` ⇒
`new List<HeadersModel>(null)` ném `ArgumentNullException` ⇒ **500 im lặng**
(đúng triệu chứng: mọi lần resolve mới đều 500, mọi lần cache-hit thì 302
— vì `HostStreamProxy` chỉ tự nối `headers_stream` khi `headers == null`).
Khi tự truyền list riêng thì phải tự gép:

```csharp
var baseHeaders = HeadersModel.InitOrNull(init.headers_stream);
var hs = new List<HeadersModel>(baseHeaders?.Count + 1 ?? 1);
if (baseHeaders != null) hs.AddRange(baseHeaders);
hs.Add(new("Referer", referer + "/"));
```

**(b) `302 → /proxy/<link-mới>` là RE-ENCRYPT bình thường**, không phải
lỗi. `ProxyAPI` trả 302 tới link mới khi link cũ quá dài. Muốn biết stream
còn sống không thì phải `curl -L` theo chuỗi, không kiểm 1 hop. `Content-Length: 0`
ở hop 302 là bình thường.

**(c) Cache resolve phải giữ MỌI thứ quyết định link còn sống.** Ví dụ
DoodStream cần `Referer`; chỉ cache URL thì lần phát thứ 2 trong 1 phút ra
link không Referer → 302 sang host chết. Lưu `"url\nreferer"` trong một
chống, tách lúc đọc.

**(d) `Http.Get` / `httpHydra.GetSpan` trả NULL im lặng khi status ≠ 200.**
`statusCodeOK: true` (mặc định) ⇒ `return null` **không ném exception**, nên
module im lặng rồi trả `503 {"msg":"playlists"}` — **dễ tưởng site chặn IP**.
Khi module list trả 503 mà log không dấu hiệu lỗi, phải soi status thật:

```csharp
using var resp = await Http.ResponseHeaders(url,
    timeoutSeconds: 10, headers: headers, httpversion: 1);
Console.WriteLine("status=" + resp?.StatusCode);   // 404? 403? 429?
```

Bài học thật (en.jable.tv, 2026-10-01): URL **thiếu dấu `/` cuối** ⇒ **404
NotFound**, không phải bị chặn. Sai lệch này mất ~5 vòng debug. Mọi khi dựng
URL cho module **luôn kết thúc bằng `/`** nếu site đã redirect sang dạng có
slash, kể cả URL phụ trong `TaxonomiesAsync` (`"/categories/"`, không phải
`"/categories"`).

**(e) Debug tạm bằng `Console.WriteLine`, không dùng Serilog.** Log native
(`~/lampac-native/lampac-native.log`) chỉ nhận dòng `Console.WriteLine` của
tiến trình; `Serilog.Log.Warning` không xuất hiện ở đó. Ghi `JableDbg ...` rồi
`lampac nstop` → xoá `~/lampac-run/cache/static` + `cache/fdb` → `lampac
nstart` (chờ ~45s) → `grep -a JableDbg ~/lampac-native/lampac-native.log`.
Dán xong thì **xoá hết**, đừng để lại trong module bàn giao.

### 15. Ghi chú site cụ thể — chỉ phần quy trình, công thức đã tách

**Công thức DoodStream và bảng server đã giải được nằm ở skill
`lampac-deobfuscate`** (F5 DoodStream, F6 Turbo, F7 gateway JavGuru,
F9 JavHDz/Plyr, F10 bảng tra nhanh 11 host). Không viết lại ở đây.

Phần **quy trình** đáng giữ lại, rút từ các site đã làm:

- **Thời hạn thật của app Lampa là 18s, không phải 30s.** Log Lampa ghi
  `GET time: 18s error ... "msg":"stream_links"` → phải vừa trong 18s.
  Công thức JavTsunami (deadline 12s, curl 3×3s) là mẫu.
- **Kẻ bóp thời gian thường là gateway, không phải popup JS.** Ở JavGuru,
  `/searcho` treo 8–17s và hay trả `520` thân 16 byte; ở JavTsunami là `Turbo`.
  Popup chỉ là UI. Chữa bằng cache resolve + warm-up, **không** gỡ popup.
- **Site throttle curl trực tiếp** (`javhd.today`: treo hết `--max-time`, chỉ đáp
  HTTP/1.1+nén, lúc được lúc không) → detail phải thử `httpHydra` trước, curl
  chỉ là fallback.
- **Mỗi `/video` đẻ một Chromium (~500MB)** → khoá `SemaphoreSlim(1,1)` quanh chỗ
  gọi browser, không thì bấm liên tục là OOM. **Đừng `kill -9` chrome của Lampac.**
- **Đổi URL nguồn ở `Uri()` thì phải xoá cache** — cache key không đổi nên vẫn trả
  kết quả cũ (`lampac nstop` → `rm -rf ~/lampac-run/cache/static ~/lampac-run/cache/fdb`
  → `lampac nstart`).
- **Module mới chưa có entry `init.conf`** → `current.conf` tự sinh từ `ModInit`
  sau restart. **Không sửa `init.conf` tay**; kiểm tra `displayindex` trên `/sisi/`.
- **Regex dài >80 ký tự** phải tách `@"..." + @"..."` nối chuỗi, đừng để một dòng
  dài hơn 112 ký tự (linter chặn).

**Danh mục kiểu khác WordPress** (JavHD làm mẫu, nguyên tắc chung — xem mục 9a):
list/search/category **không dùng chung một scheme**:

| loại | URL |
|---|---|
| list gốc (`recent/`, `popular/…`, `releaseday/`) | `?ajax=browse_videos&page=N` |
| thể loại | `?ajax=1`; trang 2+ theo `/<slug>/recent/<N>/?ajax=1` |
| search | `/search/video/?s=<q>&ajax=1[&page=N]` |

Thể loại lấy từ `/categories/` (card `<li id="category-N">`, lọc slug tube, top 50
theo count); hãng phim lấy từ **dropdown nav** → link `/search/video/?s=<tên>` và
menu trỏ `?search=<tên>`. `/channels/` ở site đó chỉ là stub — đừng dựa vào nó.

### 15b. BẪY FORM `<select>`: filter/sort chỉ chạy khi gửi ĐỦ mọi tham số

Nhiều site dựng list bằng form GET nhiều `<select>` (`genre`, `quality`,
`year`, `sort`…). Backend chỉ đọc giá trị khi **form được submit đủ bộ**;
gửi lửa một tham số thì server **im lặng bỏ qua** và trả về list mặc
định — HTTP 200, 24 phim, không lỗi gì để phát hiện bằng mắt.

PubJav (`pubjav.com`) là mẫu:
```
/movies?sort=viewed                                   -> SAI, ra y hàng sort=desc
/movies?genre=all&quality=all&year=all&sort=viewed    -> DUNG, thu tự khac hoan toan
```
Hậu quả: menu kiểu cũ (`?c=movies?genre=censored`) **âm thầm chết** — user
bấm vẫn ra `/movies`, tưởng site lỗi.

Cách chốt nhanh: mỗi sort/filter so **5 mã phim đầu** giữa URL đầy đủ và
URL mặc định, đừng chỉ nhìn `status == 200`.

Phân trang cũng theo form, 2 dạng — đọc thẳng href trong `<ul class='pagination'>`:
```
có query  -> ...&pg=N      (PubJav)
không query -> /movies/pg-N (PubJav)
```
Cứ để `Uri()` tách `?` rồi `?query&pg=N` vs `/path/pg-N` như hiện tại, đúng cả hai.

Mã phim để ghép tiêu đề tìm trong tile theo thứ tự này:
`<span class="mli-code">` → `data-hasqtip` của `<a>` → slug `/play/...` UPPER.

### 15c. VidFast — đã gác, xem skill `lampac-deobfuscate` (F8)

API web mã hoá + Cloudflare chặn headless, token gắn phiên → module `enable: false`,
code giữ lại. Toàn bộ ghi chú kỹ thuật (string-table xoay, checksum rotation,
`meatusbyway.cfd/cuid`, Vercel free vô dụng, origin 522) nằm ở F8. **Đừng mở lại
mà không đọc F8 trước.**

### 15d. Đợt fix 2026-09-30 — site đổi host, fetch race, menu nền, link bẩn

Bốn module hỏng cùng lúc (JavMoi, SexDep, Tazzly, PubJav) + HeoVl player chết.
Nguyên nhân **khác nhau từng thằng**, không có một gốc chung — đừng gộp:

| module | nguyên nhân | sửa |
|---|---|---|
| JavMoi | `x.javmoi.blog` → `z.javmoi.blog` + fetch nối tiếp treo | đổi host, race song song |
| SexDep | `x.sexdep.co.uk` 301 → `z.sexdep.co.uk` | đổi host (player 0 byte → MPEG-TS) |
| Tazzly | `tazzly.com` 301 → `phimsexmoi1.com` + whitelist chặn host mới + trang 301 không trống | đổi host, `IsSiteHost`, fallback `<1KB` |
| PubJav | HTTP/2 treo ở TLS handshake | `httpversion = 1` |
| HeoVl | m3u8 quảng cáo + pixel JWPlayer + `\u0026` | lọc theo vid, đuôi path, giải mã unicode |

**1. Site đổi host — kiểm tra 301 trước khi đụng code.**

```bash
curl -s -m 20 -D - -o /dev/null -A "$CHROME_UA" 'https://old-host/cat' | grep -iE '^(HTTP|location:)'
```

Thấy `301 → host-mới` thì đo host mới 3–4 vòng (home + category + m3u8)
rồi mới đổi `SiteHost` + toàn bộ referer/pageUrl + `manifest.json` +
`README`. Đừng quên `NormalizePageUrl`/whitelist host — host mới về mà
whitelist còn chặn host cũ thì parse ra 0 (Tazzly đã dính: card đủ 24 mà
`BuildItem` null hết). Giữ cả 2 host trong whitelist để URI cũ từ
cache/API vẫn chạy:

```csharp
static bool IsSiteHost(string host)
{
    return host.Equals("new.com", StringComparison.OrdinalIgnoreCase)
        || host.EndsWith(".new.com", StringComparison.OrdinalIgnoreCase)
        || host.Equals("old.com", StringComparison.OrdinalIgnoreCase)
        || host.EndsWith(".old.com", StringComparison.OrdinalIgnoreCase);
}
```

**2. HTTP/2 treo handshake — đo từng version, đừng đoán.**

```bash
t(){ printf '  %-8s ' "$1"; shift
  for i in 1 2 3; do curl -s -m 15 -o /dev/null \
    -w '%{http_code}/%{time_total}s ' -A "$CHROME_UA" "$@" 'https://site/'; done; echo; }
t "h1" --http1.1
t "h2" --http2
```

PubJav: h1 200/200, h2 treo (`time_appconnect=0`, ttfb=15s → 000).
IPv6 chết hẳn (000/3ms, vô hại vì fail nhanh). Sửa: `httpversion = 1`
trong `ModInit`. Player không ảnh hưởng.

**3. Fetch nối tiếp treo dây chuyền — race song song, vòng ngắn, trần cứng.**

Mẫu lỗi: `httpHydra` (timeout 20s) → fail mới `Http.Get` (20s nữa) →
`MenuAsync` fetch thêm → tổng 27–40s, app timeout ~15s. Mẫu đúng
(đã áp cho PubJav/JavMoi/Tazzly, lạnh 0.6–6s):

```csharp
async Task<string> GetPageAsync(string url)
{
    var deadline = DateTime.UtcNow.AddSeconds(14);
    while (DateTime.UtcNow < deadline)
    {
        double left = (deadline - DateTime.UtcNow).TotalSeconds;
        if (left < 1) break;
        string page = await RaceGetAsync(url, PageHeaders(),
            (int)Math.Ceiling(Math.Min(4, left)));
        if (!string.IsNullOrEmpty(page) && page.Length >= 1000)
            return page;
    }
    return null;
}

async Task<string> RaceGetAsync(string url,
    IReadOnlyList<HeadersModel> headers, int seconds)
{
    string a = null, b = null;
    var t1 = Task.Run(async () => {
        try { await httpHydra.GetSpan(url, s => a = s.ToString(), addheaders: headers); }
        catch { } });
    var t2 = Task.Run(async () => {
        try { b = await Http.Get(url, timeoutSeconds: Math.Max(6, seconds),
            httpversion: init.httpversion, proxy: proxy, headers: headers); }
        catch { } });
    var deadline = DateTime.UtcNow.AddSeconds(seconds);
    while (DateTime.UtcNow < deadline)
    {
        if (!string.IsNullOrEmpty(a)) return a;
        if (!string.IsNullOrEmpty(b)) return b;
        if (t1.IsCompleted && t2.IsCompleted) break;
        await Task.Delay(200);
    }
    return !string.IsNullOrEmpty(a) ? a : b;
}
```

Điểm mấu chốt trong `if`: **trang 301 (162 byte) không trống** nên check
`IsNullOrEmpty` không đủ — phải thêm `Length >= 1000` (trang thật 50–70KB).
Với JSON thì check `TrimStart().StartsWith("{")`.

**4. Menu chặn response — trả fallback ngay, warm ở background.**

Mẫu `await warm.WaitAsync(7s)` ở mục 9a vẫn đúng khi site khỏe; site chậm
thì 7s đó cộng vào tổng và giết lần gọi đầu. Mẫu không chặn:

```csharp
async Task<List<MenuItem>> MenuAsync()
{
    string memKey = ipkey("mod:menu");
    if (hybridCache.TryGetValue(memKey, out List<MenuItem> hit) && hit?.Count > 0)
        return hit;

    string hostLocal = host;   // capture: HttpContext có thể đã xong
    _ = Task.Run(async () => {
        try {
            var g = await TaxonomiesAsync("genres", "genre/");
            var s = await TaxonomiesAsync("studios", "studio/");
            if (g.Count > 0 || s.Count > 0)
                hybridCache.Set(memKey, ModTo.Menu(hostLocal, g, s), cacheTime(720), true);
        } catch { } });
    return ModTo.Menu(hostLocal, null, null);
}
```

**Menu + taxonomy giữ `inmemory: true`.** File cache ghi được
`List<MenuItem>`/`List<ValueTuple>` nhưng `TryGetValue` đọc lại không được
(warm log `genres=313 studios=312` mà menu vẫn 4). Giữ object sống trong
memory là chắc nhất; restart mất thì warm dựng lại (không chặn nên rẻ).

**5. Link bẩn trong player — 3 bẫy HeoVl.**

- **m3u8 quảng cáo**: trang nạp video QC song song, network intercept bắt
  cả link QC (video id khác). Lọc theo `vid` lấy từ URL embed
  (`ParseEmbed`), không có vid thì bỏ qua chức năng lọc.
- **Pixel JWPlayer**: `url.Contains(".m3u8")` khớp luôn
  `prd.jwpltx.com/.../ping.gif?...&mu=<...master.m3u8...>` → app nhận pixel
  204 No Content. Xét **đuôi `Uri.AbsolutePath`**, không `Contains`.
- **`\u0026`**: `JsonSerializer.Serialize` escape `&` → URL còn
  `master.m3u8?d=x\u0026e=...`, CDN đọc sai tham số → 401. Giải mã
  `\\u([0-9a-fA-F]{4})` sau khi lấy ra (`NormalizeStreamUrl`).
- **Đánh số từ 1**: mẫu `links.Count == 0 ? ""` bỏ số ở link đầu
  (`...HLS` rồi `...HLS 2`). Có đúng 3 bản sao (network intercept, JW
  playlist, config fallback) — sửa hết, đừng sửa 1 chỗ rồi tưởng xong.

**6. Đọc link thô khi chẩn đoán player** — tắt `streamproxy` tạm trong
`init.conf` (`{"SexDep":{"streamproxy":false}}`), restart, đọc `Location`,
xong **xóa key đó** để về mặc định. Đừng để sót override trong init.conf.

**7. Playwright tự hồi phục (Shared/, đã commit `f035b144`).**

Chrome bị OOM killer giết nhưng biến C# `browser` vẫn trỏ object chết →
`browser == null` ra false → module Playwright 503 trong ~5ms. Sửa trong
`Shared/PlaywrightCore/Chromium.cs`: `IsBrowserAlive()` (null +
`IsConnected`), `TryRelaunchAsync()` (chờ cron tối đa 15s, cooldown 8s),
`TryDisposeStale()` (bỏ handle cũ trước khi launch lại).

Build `Shared.dll` **phải trong proot** (`csc` là binary glibc) + 3 biến
tránh lỗi `GC: Reserving 256 GiB failed`. Alias sẵn trong `~/.bashrc`:

```bash
alias lsb='unset LD_PRELOAD; proot-distro login ubuntu -- bash -c "export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_GCHeapHardLimitPercent=20 DOTNET_gcServer=0 DOTNET_GCHeapCount=2; cd /data/data/com.termux/files/home/lampac/Shared && /opt/dotnet/dotnet build -c Release -o /data/data/com.termux/files/usr/tmp/opencode/shared-out --nologo -v minimal"'
alias lsdg='cp /data/data/com.termux/files/usr/tmp/opencode/shared-out/Shared.dll ~/lampac-run/Shared.dll && echo "deploy Shared.dll ok" && lampac nstop; sleep 2; rm -rf ~/lampac-run/cache/static ~/lampac-run/cache/fdb; lampac nstart'
```

Cờ Chrome tiết kiệm RAM trong `init.conf` (`chromium.Args`):
`--renderer-process-limit=2 --disable-extensions
--disable-background-networking --disable-component-update --disable-sync
--no-first-run --disable-default-apps --mute-audio
--js-flags=--max-old-space-size=384`. Đo trước khi ghi: 1254MB → 955MB.

**8. Git — tách hunk `displayindex`, cứu pack hỏng.**

- File lẫn 2 nhóm (host + `displayindex` trong cùng `ModInit.cs`): checkout
  bản HEAD → `sed` đúng phần cần → `git add` → chép bản đầy đủ về working
  tree. Index = nhóm cần, working tree giữ phần còn lại.
- `git add` báo `unable to read tree (<hash>)`: pack là **symlink vào file
  tạm proot** (`.l2s/.l2s.tmp_*`) đã bị dọn. `git fetch`/`--refetch` không
  cứu được (server gửi delta trên object không tồn tại). Làm: `git clone
  --bare` ra chỗ khác → chép `*.pack`/`*.idx` vào `.git/objects/pack/` →
  xóa `multi-pack-index` (tự sinh lại). Không đụng working tree.

**9. Số trần để đo.** App timeout ~15s. Lạnh đạt: home/cat 0.6–6s,
player resolve <10s. `time_total` < 0.01s = cache (đừng tưởng site nhanh).
Verify stream tới cùng: playlist 200 + segment `file` báo đúng
`MPEG transport stream data` (byte đồng bộ `0x47`).

