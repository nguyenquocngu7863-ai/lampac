# CÔNG THỨC TORRENT — Lampac SISI module

> Đã verify 2026-11-30 (JavDB). Copy file này khi làm site torrent mới.

## 1) TorrServer ngoài

```csharp
// Service.cs
public const string TorrHost = "http://<host>:<port>";
public const string TorrPass = "";   // rỗng = không --httpauth
```

## 2) Luồng phát (Controller.cs)

```csharp
string auth = string.IsNullOrEmpty(JavdbTo.TorrPass) ? null
    : "Basic " + Convert.ToBase64String(
        System.Text.Encoding.UTF8.GetBytes($"ts:{JavdbTo.TorrPass}"));

// B1: add → hash
string body = "{\"action\":\"add\",\"link\":\"" +
    mag.Replace("\\", "\\\\").Replace("\"", "\\\"") +
    "\",\"title\":\"\",\"poster\":\"\",\"save_to_db\":false}";
string resp = await Http.Post($"{TorrHost}/torrents", body, timeoutSeconds: 20,
    headers: auth == null ? HeadersModel.Init("Content-Type", "application/json")
                          : HeadersModel.Init(("Content-Type","application/json"), ("Authorization", auth)));
// → regex "\"hash\"\\s*:\\s*\"([^\"]+)\""
if (string.IsNullOrEmpty(hash))
    return OnError("torrserver_add_fail", refresh_proxy: false);

// B2: chọn index file lớn nhất
int idx = await BestIndexAsync(auth, hash);

// B3: warmup nền rồi redirect
Warmup(hash, idx);
return Redirect($"{TorrHost}/stream?link={HttpUtility.UrlEncode(hash)}&index={idx}&play");
```

## 3) BestIndexAsync

```csharp
async Task<int> BestIndexAsync(string auth, string hash)
{
    string memKey = ipkey($"<site>:tsidx:{hash}");
    if (hybridCache.TryGetValue(memKey, out int cached)) return cached;

    int best = 0; long bestLen = -1;
    for (int attempt = 0; attempt < 6 && bestLen <= 0; attempt++)
    {
        if (attempt > 0) await Task.Delay(1500);   // chờ metadata
        try
        {
            string body = "{\"action\":\"get\",\"hash\":\"" + hash + "\"}";
            string resp = await Http.Post($"{TorrHost}/torrents", body, timeoutSeconds: 12,
                headers: auth == null ? HeadersModel.Init("Content-Type","application/json")
                                      : HeadersModel.Init(("Content-Type","application/json"),("Authorization",auth)));
            if (string.IsNullOrEmpty(resp)) continue;

            var re = new Regex("\\{\\s*\"id\"\\s*:\\s*(\\d+)\\s*,\\s*\"path\"\\s*:\\s*\"[^\"]*\"\\s*,\\s*\"length\"\\s*:\\s*(\\d+)");
            foreach (Match m in re.Matches(resp))
                if (long.TryParse(m.Groups[2].Value, out long len) && len > bestLen)
                { bestLen = len; int.TryParse(m.Groups[1].Value, out best); }
        }
        catch { }
    }
    hybridCache.Set(memKey, best, cacheTime(180));
    return best;
}
```

## 4) Warmup (giảm timeout lần đầu)

```csharp
static readonly ConcurrentDictionary<string, DateTime> _warm = new();

void Warmup(string hash, int idx)
{
    string key = hash + ":" + idx;
    if (_warm.TryGetValue(key, out var at) && DateTime.UtcNow - at < TimeSpan.FromMinutes(10))
        return;
    _warm[key] = DateTime.UtcNow;

    string url = $"{TorrHost}/stream?link={Uri.EscapeDataString(hash)}&index={idx}&play";
    _ = Task.Run(async () =>
    {
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
            using var resp = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cts.Token);
            if (!resp.IsSuccessStatusCode) return;
            using var st = await resp.Content.ReadAsStreamAsync(cts.Token);
            var buf = new byte[64 * 1024];
            await st.ReadAsync(buf.AsMemory(0, buf.Length), cts.Token);
        }
        catch { }
    });
}
```

## 5) FAQ / bẫy

| Hiện tượng | Nguyên nhân | Cách xử |
|---|---|---|
| `add` treo >60s | server hỏng / chặn IP | đổi server; ĐỪNG dùng của người khác |
| `file_stats` rỗng | chưa có metadata | retry 6×1.5s |
| `index=0` ra 34 byte | torrent có .nfo đứng trước | chọn length lớn nhất |
| Lần 1 timeout, lần 2 mới phát | preload 32MB của TorrServer | bình thường, dùng Warmup |
| `404` sau vài phút | TorrServer tự dọn torrent | cache hash ngắn (30s) |
| `SIGSYS` khi chạy TorrServer local | Android chặn `faccessat2` | wrapper C + proot (xem JavDB/README.md) |

## 6) TorrServer local (nếu không có server ngoài)

```csharp
public const string TorrHost = "http://127.0.0.1:9085";
// + đọc pass từ data/ts/accs.db mỗi restart
```
Cần `~/bin/ts-keepalive start` sau mỗi `lampac restart` (accs.db bị ghi đè pass mới).

## 7) Module tham chiếu đã chạy được

`Modules/Adult/JavDB/` — home, phân trang, search, sort, popup 6 nhóm, phim liên quan,
badge poster, stream TorrServer. Đo: 5.28 MB/s, 290MB/55s.
