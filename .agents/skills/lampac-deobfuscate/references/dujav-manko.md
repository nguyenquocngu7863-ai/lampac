# F16, F18: DuJav 2-backend, Manko

> Tách từ SKILL.md để giữ ngữ cảnh gọn. Nội dung giữ nguyên bản gốc; luật cứng và nguyên tắc bắt buộc nằm trong SKILL.md. Skill: lampac-deobfuscate.

## F16. DuJav 2-backend — `uncenxcdn` direct + `helvid` qua play page upload18

**Nhận diện:** trang phim `d.dujav.com/vi/<cat>/<slug>` → `<iframe src="/watch/<wslug>">`;
`GET /api/player/<wslug>` (+Referer trang phim) → `{"url":"/watch/t/<token>"}`;
token page **có hoặc không có** `window.PLAYER_CONFIG = {"m3u8":"https://helvid.com/m/…","videoKey":"…"}`.
**Ví dụ thật:** `d.dujav.com/vi/uncen-leak/ssis-922-uncen` (backend 1),
`d.dujav.com/vi/uncensored/pacopacomama-081419-003` (backend 2).

**Định tuyến (bắt buộc — regex loose ăn cắp URL helvid sang nhánh direct là bug):**
có `PLAYER_CONFIG` chứa `helvid` → nhánh helvid; ngược lại → nhánh direct.

**Nhánh 1 — direct (toàn bộ `uncen-leak`, ~20%):** m3u8 tuyệt đối trong token
page (`https://uncenxcdn.com/<slug>/playlist.m3u8`, master 1080p). Không CF,
không cookie, không Referer. Validate: GET ra 200 + `#EXTM3U` (regex có thể vớ
URL tracker `.m3u8` trong query — bài học HeoVl).

**Nhánh 2 — helvid (~80%):**
1) `GET https://upload18.org/play/index/<videoKey>` (+Referer trang phim,
   `videoKey` lấy từ `PLAYER_CONFIG`, không cần `sid`/`rid`) → cookie `u18ps`.
2) `GET <m3u8 từ PLAYER_CONFIG>` (+Referer = trang play upload18 + cookie) →
   200 `#EXTM3U` + `#U18-CANARY`.
3) Phát qua stream proxy, kèm **cả cookie lẫn Referer upload18** vào master +
   segment (proxy tự rewrite URL segment về mình). URL ký theo IP (`i=<ip>/24`)
   → resolve và phát phải cùng egress (app direct `manifestLoadError`).

```csharp
// Trich xuat (Service)
Match f = Regex.Match(page, @"<iframe\b[^>]*\bsrc=""/watch/([^""]+)""", RegexOptions.IgnoreCase);
Match tok = Regex.Match(api, @"""url"":""([^""]+)""");
Match m = Regex.Match(tokenHtml, @"window\.PLAYER_CONFIG\s*=\s*(\{.*?\});", RegexOptions.Singleline);
using var doc = JsonDocument.Parse(m.Groups[1].Value);
string m3u8 = doc.RootElement.GetProperty("m3u8").GetString();      // helvid
string vkey = doc.RootElement.GetProperty("videoKey").GetString(); // -> u18 play page
```

**Hằng số đã đo:**

| thứ | giá trị | kết quả đo |
|---|---|---|
| token `/watch/t/…` dùng lại | cùng token GET nhiều lần | 200 mọi lần (không single-use) |
| trang play u18 không `sid`/`rid` | `GET /play/index/<vkey>` | 200 + `PLAYER_CONFIG`, đủ cookie |
| m3u8 helvid thiếu Referer u18/cookie | plain fetch | 403 CF / 404 origin |
| m3u8 helvid đủ Referer u18 + `u18ps` | python/curl/.NET/proxy | 200 mọi stack (TLS/UA không phải điều kiện) |
| Chrome headless lấy clearance | imitationHuman + click checkbox + proxy IP sạch | CF giữ challenge 30s+ → **bỏ** |
| segment helvid qua proxy có cookie+ref | app phát | 200, URL rewrite về proxy |

**Bẫy:**
1. Regex `https?://…\.m3u8` vớ URL helvid trong `PLAYER_CONFIG` → nhánh direct
   không cookie → proxy 404. Luôn định tuyến bằng `PLAYER_CONFIG` trước.
2. Cookie cache dạng `string` trần trong hybridCache **miss liên tục** (cùng key,
   ghi xong đọc không thấy); gói `{"packed": "cookie\nreferer"}` (`Dictionary`)
   thì hit. Chưa rõ nguyên nhân gốc.
3. Đừng nhầm `d=` trong URL ký (`d=android`/`d=chromium` theo UA lúc mint) với
   điều kiện phát — đổi UA không đổi kết quả khi đủ chuỗi session.
4. IP-bind (`i=<server-ip>/24`): resolve direct IP nào thì phát phải cùng IP đó.
   Module bật `useproxy=geo` là stream đi IP khác → 404 (DuJav để direct toàn
   tuyến; site list không chặn IP này).

**Đã dùng ở:** `dujav` (2 backend end-to-end qua proxy Lampac).

---

## F18. Manko (`manko.fun` / `healertanker.com`) — SPA xn-codec + Wasabi `/stream` + helvid UA-bind

**Nhận diện:** SPA (`/dist/build.js`), list/search/detail đều là JSON
`{"data":"<xn>","total":N}` trên `healertanker.com` (fallback `robustx.shop`);
detail có `wasabi_embed_url` (`https://<wasabi-host>/e/<hash>?poster=…`) +
`upload18_player: ["https://upload18.com/play/index/<key>"]` (+ `mmtv_embed`
là CF challenge khi curl thường → xem **F19**). Bundle có `Bt()` (fetch `https://<window.ip>/<path>`,
`window.ip='healertanker.com'`, `window.ip2='robustx.shop'`) và codec `xn`
(alphabet 91 ký tự).
**Ví dụ thật:** `manko.fun/home`, detail `healertanker.com/swx/movie/detail/6ac9414f131836087e22bed0`
(ALDN-617), play `upload18.com/play/index/ALDN-617-clone-8ab6b3`.

**Chuỗi resolve:**
1) List/search: `GET healertanker.com/swx/movie/search?<params>&can18=true`
   (+Referer `manko.fun/home`) → `XnDecode(data)` → array `{_id,title,
   thumbnail_image,wasabi_url_1,…}`. Genre/country dùng `genre=` / `country=`;
   taxonomy là plain array (`/common/list-genre` 115 mục, `/common/country-list`
   ~1000 mục, không mã hoá).
2) Detail: `GET /swx/movie/detail/<_id>` → `XnDecode` → `{wasabi_embed_url,
   upload18_player[], cover_image, tags[]}`. Server1 = wasabi, server2 = upload18.
3) Server1 (Wasabi): `GET <embed>/stream?id=<hash>` (+Referer = embed,
   giữ nguyên query `?poster=`) → `{"media":{"stream":"…/video.m3u8"}}`.
4) Server2 (helvid, họ F16 nhưng **bind UA**): play page → `PLAYER_CONFIG =
   {"m3u8":"https://helvid.com/m/…","videoKey":"…"}` → `GET upload18.org/play/index/<key>`
   (lấy cookie `u18ps`, dự phòng) → `GET m3u8` với Referer = trang play u18.
   **Mọi fetch trong chuỗi phải dùng `Shared.Services.Http.UserAgent`** (xem Bẫy 2).

```csharp
// 1) xn decode — port nguyên từ bundle (đã verify search/detail/genre)
const string Alpha = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789!#$%&()*+,./:;<=>?@[]^_`{|}~\"";
public static string XnDecode(string e)
{
    if (string.IsNullOrEmpty(e)) return "";
    var bytes = new List<byte>(e.Length);
    int a = 0, i = 0, o = -1;
    foreach (char ch in e)
    {
        int l = Alpha.IndexOf(ch);
        if (l < 0) continue;
        if (o < 0) { o = l; continue; }
        o = o + 91 * l;          // GIỮ o mới cho dòng dưới (xem Bẫy 1)
        a |= o << i;
        i += ((8191 & o) > 88 ? 13 : 14);
        while (i > 7) { bytes.Add((byte)(255 & a)); a >>= 8; i -= 8; }
        o = -1;
    }
    if (o > -1) bytes.Add((byte)(255 & (a | o << i)));
    return Encoding.UTF8.GetString(bytes.ToArray());
}

// 3) Wasabi /stream
public static string WasabiHashId(string embedUrl)
{
    if (string.IsNullOrEmpty(embedUrl)) return null;
    var m = Regex.Match(embedUrl, @"/e/([a-zA-Z0-9_]+)", RegexOptions.IgnoreCase);
    return m.Success ? m.Groups[1].Value : null;
}
public static string WasabiStreamUrl(string embedUrl, string hashId)
{
    if (string.IsNullOrEmpty(embedUrl) || string.IsNullOrEmpty(hashId)) return null;
    var u = new Uri(embedUrl);
    string api = u.GetLeftPart(UriPartial.Authority) + "/stream" + u.Query;
    return api + (u.Query.Contains("?") ? "&" : "?") + "id=" + hashId;
}
// -> GET api (Referer = embed) -> {"media":{"stream":"…/video.m3u8"}}
// Wasabi m3u8 direct 200 khi có Referer embed; proxy giữ nguyên Referer đó.
```

**Hằng số đã đo:**
| thứ | giá trị | kết quả đo |
|---|---|---|
| `window.ip` / `ip2` (từ `/` + `/home`) | `healertanker.com` / `robustx.shop` | cả 2 đều 200 `/common/list-genre` |
| list-genre / country-list | plain `{"data":[…]}` | 115 genre / ~1000 country (parse còn 928 sau dedup + lọc dài) |
| `genre=Creampie` / `country=MOODYZ` | `…/search?…&genre=` / `&country=` | total 96506 / 7317, item đầu giải đúng |
| home `most_popular` | `search?page=1&size=24&most_popular=true&can18=true` | 24 item, pg2 ∩ pg1 = 0 |
| sv1 `/stream?id=` + Referer embed | `sadie-shop.site` → `jool.…/video.m3u8` | 200; proxy playlist 200 (526 B, 720p) |
| sv2 helvid UA/120 + Referer u18 | `Chrome/120.0.0.0` | **404** `Not Found` |
| sv2 helvid UA/146 + Referer u18 | `Chrome/146.0.0.0` (= `Http.UserAgent`) | **200** `#EXTM3U` (cả nocache lẫn noref đều 200) |
| sv2 proxy playlist (sau fix) | qua `/proxy/<token>` | 200, 606991 B, `#EXTM3U` + `#U18-CANARY` |
| `mmtv_embed` (`7mmtv.sx…play.php?id=`) | GET trực tiếp | 200, nhưng thân là **CF challenge** khi curl thường → xem **F19** (SP: `play.php` trả `sources[]`) |
| detail 8 phim random | `wasabi_embed_url` + `upload18_player[0]` | 8/8 có cả 2 (7/8 có thêm `mmtv_embed`) |

**Bẫy:**
1. **Port `xn` sai thứ tự dùng `o`.** JS gốc: `a |= (o += 91*l) << i; i += ((8191&o)>88?13:14)` —
   `o` mới được dùng ở cả 2 chỗ. Bản C# đầu viết `a |= (o + 91*l) << i; i += ((8191&o)>88?13:14)`
   (dùng `o` CŨ ở dòng 2) → decode ra rác → home 503 `playlists` dù `bodyLen=20974`
   đúng. Fix: `o = o + 91*l;` trước rồi mới dùng `o`.
2. **Server2 bind đúng UA lúc mint (F14).** Verify cũ dùng UA Android Chrome/120 →
   helvid 404 → module báo lỗi dù URL đúng. Đo tách biến trên cùng URL, cùng thời
   điểm: UA/120 → 404, UA/146 → 200. Fix: mọi fetch chuỗi server2 (play page, u18,
   master, verify) dùng `HelvidUA = Shared.Services.Http.UserAgent`.
3. **Proxy ghi đè UA** (`ProxyAPI.Utilities.cs:115` merge `Http.defaultFullHeaders`).
   Dùng UA riêng trong module thì resolve 200 nhưng proxy phát 403/404. Dùng
   `Http.UserAgent` thì resolve UA == proxy UA → khớp ràng buộc token↔UA.
4. **Cookie `u18ps` chỉ dự phòng.** helvid chấp nhận Referer u18 + UA đúng là 200
   (đo noref cũng 200); thiếu cookie vẫn chạy. Đừng gate resolve bằng "có cookie".
5. **`mmtv_embed` (7mmtv `play.php`) là CF challenge với curl thường**, nhưng **resolve được qua `sources[]`** — xem **F19** (SP).
6. **Country 1000 mục → `DirBuckets` ≤300/submenu** (như JavGuru); genre 115 mục để
   phẳng 1 submenu.

**Đã dùng ở:** `manko` (2 server end-to-end qua proxy: sv1 Wasabi 720p, sv2 helvid 1080p).

---
