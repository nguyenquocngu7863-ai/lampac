# F4–F7: Playmate, DoodStream, Turbo, JavGuru gateway

> Tách từ SKILL.md để giữ ngữ cảnh gọn. Nội dung giữ nguyên bản gốc; luật cứng và nguyên tắc bắt buộc nằm trong SKILL.md. Skill: lampac-deobfuscate.

## F4. Playmate (`playmate.to`) — POST `/api/s`, field `sx`

**Nhận diện:** iframe `https://playmate.to/embed/<id>`. Player là jwplayer +
CryptoJS + pako, **không** phải họ UPN, **không** có `/api/v1`.

```
POST https://<host>/api/s
     body: {"c":"<id>","d":"desktop"}
     -> JSON, field "sx" = URL master dạng .txt
```

```csharp
public static string PlaymateSource(string json)
{
    var m = Regex.Match(json, "\"sx\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.IgnoreCase);
    return m.Success ? m.Groups[1].Value.Replace("\\/", "/") : null;
}
```

Đã đo end-to-end:
- master `https://frv2.plauymito.live/hls/<token>/master.txt` (379 byte)
  → variant `index_avc_1080p.txt` (331.972 byte) → segment `.css` **2.060 byte**.
- **Segment đuôi `.css` nhưng nội dung là MPEG-TS thật** (`Content-Type: text/css`,
  magic `47 40 11 10`). Không phải file CSS, không cần sửa gì.
- **Không cần Referer** (200 với cả master/variant/segment) → trả thẳng master cho
  app tự nối tiếp.
- `d` (device) **không** bị server kiểm tra — `"desktop"` chạy với mọi UA.
- Master/variant/segment đều **URL relative** → Lampa tự rewrite.

**Đã dùng ở:** JavCt (server PM).

## F5. DoodStream — công thức dùng lại được cho site bất kỳ

DoodStream **không** cần giải packer, không token phức tạp: chỉ 3 bước và
2 điều kiện bắt buộc. Nên để cuối bảng — cứu được mọi site chết server khác.

**Nhận diện (không cần tải trang):** chuỗi `pass_md5/` trong thân embed. Tên host
đổi liên tục (`playmogo.com`, …) nên **đừng hardcode danh sách host**.
Đã gặp: `vide0.net/e/<id>`, `dooood.com/e/<id>`.

```
1) GET <embedUrl>  (-L, Referer = site của ta)
      -> thân HTML chứa  pass_md5/<hash>/<token>
      -> host API = url_effective CẮT TẠI "/e/"

2) GET https://<hostAPI>/pass_md5/<hash>/<token>?referer=<domain-site>
      Referer: https://<domain-site>/
      -> trả TEXT THUẦN: https://<rand>.cloudatacdn.com/<path>/<file>
      -> đôi khi trả "RELOAD" -> phải tải lại embed rồi thử lại

3) Ghép query rồi đưa qua proxy:
      <mp4>?token=<token>&expiry=<unix_ms>
      Referer: https://<hostAPI>/
```

`token` = **phần cuối** của đường dẫn `pass_md5` (không phải id embed).

**Hai điều kiện bắt buộc — đã test từng trường hợp:**

| Referer | query | kết quả |
|---|---|---|
| ✅ | ✅ | **206, `video/mp4`, 485 MB** |
| ✅ | ❌ | 302 → `*.dood.video` |
| ❌ | ✅ | 302 → `*.dood.video` |
| ❌ | ❌ | 302 → `*.dood.video` |

Giá trị token/expiry **không quan trọng** (token sai, thiếu `expiry` vẫn 206) —
chỉ cần URL *có* query string. Referer thì phải **đúng host API**.

```csharp
public static async Task<(string url, string referer)> DoodSourceAsync(
    string embedUrl, int maxTime = 6, long deadline = 0)
{
    if (string.IsNullOrEmpty(embedUrl)) return (null, null);

    var got = await CurlGetUrl(embedUrl, SiteHost + "/", maxTime, true);  // phải -L
    var m = Regex.Match(got.body ?? "", @"(pass_md5/[A-Za-z0-9_\-]+/[A-Za-z0-9]+)");
    if (!m.Success) return (null, null);

    string api = "";
    if (!string.IsNullOrEmpty(got.finalUrl))
    {
        int at = got.finalUrl.IndexOf("/e/", StringComparison.OrdinalIgnoreCase);
        if (at > 8) api = got.finalUrl[..at];
    }
    if (string.IsNullOrEmpty(api)) return (null, null);

    string src = await CurlGetRetry($"{api}/{m.Groups[1].Value}?referer=javtsunami.com",
        SiteHost + "/", null, 4, maxTime, deadline);
    src = (src ?? "").Trim();
    if (!src.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return (null, null);

    string token = m.Groups[1].Value.Split('/')[^1];
    long expiry = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    return (src + (src.Contains('?') ? "&" : "?")
             + $"token={token}&expiry={expiry}", api);
}
```

**Sáu bẫy:**

1. **`*.dood.video` trỏ `127.0.0.1` ở MỌI public DNS** (Cloudflare DoH, Google
   DoH, quad9, OpenDNS) — DoodStream tự sinkhole CDN của chính nó. Đây là 302 khi
   thiếu điều kiện, **không** phải DNS hỏng. **Đừng probe server-side rồi chặn
   link** — bản cũ đã dính, gate giết đúng server duy nhất còn sống của phim cũ.
   Server-side probe chỉ dùng để **xếp thứ tự ưu tiên** và ghi log.
2. **App không gửi được `Referer`** → bắt buộc qua stream proxy. Nhưng Referer phải
   **gán riêng cho nhánh này**, không thêm vào `headers_stream` (CDN Turbo trả 429).
3. Referer DoodStream là **per-video**, host API đổi theo từng video → **không**
   gán tĩnh trong `StreamHeaders(label)`; phải đi cùng kết quả resolve ra
   Controller rồi `StreamHeaders(label, referer)`.
4. **Đuôi URL phải `.mp4`** — đừng phát mp4 qua route `.m3u8`, app sẽ báo
   `no EXTM3U delimiter` và tưởng module hỏng.
5. **Cache phải giữ cả referer**, không chỉ URL — lưu `"url\nreferer"` trong một
   chống, tách lúc đọc.
6. Gateway của site **có thể 302 thẳng sang embed, không có trang player**
   (`jav.guru/searcho/?hr=…` → `vide0.net/e/<id>`). Phải có biến thể `CurlGetUrl`
   trả **kèm `url_effective`** (đã follow hết redirect) rồi mới chạy công thức.
   `curl -s -w '%{redirect_url}'` chỉ 1 hop — không dùng cho nhiều hop.

**Công thức đã chạy y hệt trên 3 site** không sửa một dòng: JavTsunami (`vide0.net`),
JavGuru (`STREAM DD`), JavHD (`dooood.com`, chỉ khác `?referer=javhd.today`). Đó là
bằng chứng nó là công thức chung, không phải hack cho một domain.

**Đã dùng ở:** JavTsunami, JavGuru, JavHD, JavCt (server FL, `playmogo.com`).

**Ghép query:** `(Contains('?') ? "&" : "?") + "token=..."`. Mẫu cũ
(`"" + "?token="`) ra `"&?token="` khi src đã có query.

## F6. Turbo (`turbovid.vip`, `turboviplay.com`) — `data-hash`

```
trang player  →  data-hash="<master.m3u8>"
master 2 level  →  tách variant ở SERVER, trả playlist đã phẳng
dự phòng: .m3u8 absolute đầu tiên  →  var urlPlay  (mp4)
```

- **Ưu tiên `data-hash` trước `.m3u8` absolute trước `urlPlay`.** Đảo ngược thứ
  tự này là lỗi kinh điển.
- Master có thể ra host khác: `emturbovid.com` → `e0x.etvp.cc`, `hls5`/`gs12.turbosplayer.com`.
- **Cấm Referer jav.guru** (CDN trả 429).
- **Đa dạng** — phải đo ở `/vidosik`, không đoán theo tên server: JavGuru TV trên 5
  phim mẫu → 3 phim mp4 (`e0x.etvp.cc`), 2 phim HLS. Không có quy tắc tĩnh nào đúng.
- Gateway `/searcho` hay trả `520` thân 16 byte và treo 8–17s → cache resolve
  `hybridCache` 10 phút + warm-up `Task.WhenAll`.

## F7. JavGuru gateway — đảo token

```
trang detail  →  data-localize="<token>"  +  var <token> = {…,"iframe_url":"<base64>"}
base64        →  /searcho/?<r>d=<tok>
đảo ngược <tok>  →  /searcho/?<r>r=<rev>     (gateway)
302           →  trang player               →  F1 / F5 / F6
```

**Rtype giữ nguyên chữ cái đầu:** `ud→ur`, `xd→xr`, `td→tr`, `ed→er`, `hd→hr`, `od→or`.
Đừng cứng cột chữ cái — soi `pass_md5/` trong thân rồi mới tin.

| server | rtype | host player | dạng link | tốc độ / lưu ý |
|---|---|---|---|---|
| TV (turbo) | `u` | emturbovid.com, `e0x.etvp.cc` | **đa dạng** mp4/HLS | nhanh 1080p; chập chờn vì `/searcho` trả `520` |
| DD (DoodStream) | `h` | **không có player** — 302 thẳng `vide0.net/e/<id>` | mp4 cố định | nhanh, ổn định nhất |
| JK (maxstream) | `o` | maxstream.org | packer base36 → `file:"…m3u8"` | cần Referer maxstream; strip `accept-language` + ép UA Android + bỏ `sec-ch-ua-*` |
| LU (lulustream) | `e` | streamhihi.com → `*.tnmr.org` | packer base36 → `sources:[{file:master}]` | strip header như JK cho `*.tnmr.org` |
| SB (StreamHG) | `x` | javclan.com | `var links` hls4/3/2 | chập chờn: gateway treo 8–17s, `cdn-centaurus` bóp ~26KB/s (xem được nhưng **không tua được** — đã xác nhận trên web, không phải lỗi code) |
| VO | `t` | — | **chưa làm** | đứng sau DD, nguồn dự phòng |

Ba bẫy đã dính:
1. `PlayerJsFile` vớt bùa `.m3u8` absolute đầu tiên — với SB đó là `hls2` trong
   khi `hls4` mới sống. **Ưu tiên `var links` trước `PlayerJsFile`** (nhận diện
   gateway `?xr=`).
2. `IsSbGateway` match sai param (`xd` trong `iframe_url` nhưng `xr` sau khi đảo)
   → cả nhánh SB tắt âm thầm, log vẫn `jsFile=ok`. **Luôn log `sbLinks=N`.**
3. App Lampa `manifestLoadTimeout` ~10s trong khi SB resolve 6–15s → app cắt trước.
   Chữa bằng cache 10 phút + warm-up trong `/vidosik`.
