# F8, F9, F9b, F12: VidFast, JavHDz/savedvids, RC4 WPS iframe-loader

> Tách từ SKILL.md để giữ ngữ cảnh gọn. Nội dung giữ nguyên bản gốc; luật cứng và nguyên tắc bắt buộc nằm trong SKILL.md. Skill: lampac-deobfuscate.

## F8. VidFast (`*.top`) — chưa xong, ghi lại để khỏi đo lại

- **Backend:** `https://<host>.top/vd/<TOKEN>/master.m3u8` (+ `sd/8/index-s1080p-v1-a1.m3u8`,
  `index-s2160p-v1-a1.m3u8`, `init-s2160p-v1-a1.mp4`). Token kèm
  `Referer: https://vidfast.vc/` (+ UA) là chạy 200/206, **không** gắn IP.
  `?server=<ten>` được chấp nhận (SSR phản chiếu tên).
- **Phần khó là mint token:** API mã hoá qua `/decrypter-worker.js`, SSR không
  chứa URL stream. Cloudflare challenge + 403 khi mở bằng headless Chromium (thấy
  `cf-footer-ip-reveal`), React không nở.
- `meatusbyway.cfd/cuid` (POST) + endpoint mã hoá: **string-table xoay**
  `c6(e) = c2()[e-123]`, **checksum rotation** `518402`, header `X-Csrf-Token` tính.
  Cần headed+Xvfb hoặc chạy sandbox crypto.
- **Origin hay 522** (curl + Jina cũng chết) → check trước khi mở lại.
- **Cloudflare KHÔNG chặn fetch thường**: curl/Jina vào thẳng `200`, chỉ Chrome
  headless dừng ở `FETCHING, ONE MOMENT...`.
- Vercel free **vô dụng** cho resolve cần JS (10s timeout, không Chromium).
- Plugin JS thuần trong Lampa **không** qua được CORS (không có ACAO) — đừng làm lại.
- Kết luận 2026-09-28: **gác** (API web bất ổn, token gắn phiên), module
  `enable: false` nhưng code giữ lại. VidSrc chết y hệt cùng thời điểm — lỗi
  mạng/hạ tầng, không phải lỗi module.

## F9. JavHDz / savedvids — Plyr `FIRST.playlist`

```
embed.php →  var FIRST.playlist  →  /tb_playlist.php?t=<token>
media 1 level, segment absolute trên googleusercontent
tiền tố PNG  →  KHÔNG cần proxy, patch PngStripLoader trong lampainit.js đã cắt sẵn
```
Mirror: `worker3.savedvids.com`. Nhận diện bằng chuỗi `javhdz`/`savedv`, **đừng
khớp nguyên domain**. 4 nút server (Myserver/Topserver/Maxcloud/Bpserver) mỗi
nút giữ một `data-embeds` array mirror → parse theo `data-name` trên `<button>`,
lấy URL đầu array.

## F9b. JavHDz 3 nút mới 2026-10-07 — Fast (F4) / ST / Limecloud + Streamtape

Site thêm 3 nút `data-embeds` + giữ nút `data-embed` đơn cho Streamtape.
Embed chặn curl đơn khi mở trực tiếp (`window.self === window.top` → "Direct
access not allowed") nhưng **curl system (UA Chrome + Referer site) vẫn lấy
được HTML** — trừ Streamtape (xem cuối).

| nút | file | `FIRST` | resolve |
|---|---|---|---|
| Fastserver | `embed_server10.php` | `{"type":"f4","playlist":"/f4_playlist.php?u=<f4scdn…>","playlist_origin":"https://<f4scdn…>/playlist.m3u8"}` | **ƯU TIÊN `playlist_origin`** (direct CDN, Range 206 → tua mượt như PubJav F4). Gateway `f4_playlist.php?u=` trả 200 nhưng **không hỗ trợ Range** → tua kẹt |
| STserver | `embed_server9.php` | `{"type":"streamtape","media":"/universal-stream/<hash>"}` | ghép host embed → mp4 direct (verified 206 `video/mp4`) |
| Limecloud | `embed_server4.php` | `{"type":"voe","src":"/universal-stream-hls/<hash>/playlist.m3u8"}` | ghép host embed → HLS (segment `/r?u=<base64>` Range 206 `video/MP2T`) |

**Bẫy:**
- Mirror `stream.javhdz.today` (không số) **CHẾT** (len=0 cả http2/1.1) trong khi
  8 mirror còn lại (`stream2/3/4/5/10`, `worker2/3/5.savedvids.com`) OK —
  Limecloud để mirror chết đầu array nên phải **bỏ qua host trần**, lấy mirror
  đánh số. Các nút khác để `stream10…` đầu nên không sao.
- `"Fastserver"` chứa `"stserver"` (`fa-STSERVER`) → `Has(label,"STserver")`
  nhận nhầm thành mp4. **Check `Fastserver` TRƯỚC `STserver`** trong
  `ServerKind` (Rank đã đúng thứ tự nên không sao).
- Token `p=` trong embed hết hạn nhanh (~10–15 phút) + site throttle khi Dí
  nhiều → parse detail cache lâu sẽ cho mirror chết dần. Giữ cache server ngắn
  hoặc đổi key khi sửa logic parse.
- Streamtape (`streamtape.net/e/<id>`): trang embed có **HAI token**
  (`<div id="robotlink">…token=CŨ</div>` → API 500; script gán lại
  `'//streamt'+('xcdape.net/get_video?id=…token=MỚI').substring(2).substring(1)`
  → 302 CDN). Ghép tay: `tail` sau 2 `substring` + head `'//streamt'`, cắt từ
  `id=`, gọi `https://strtape.cloud/get_video?<tail>` (công thức SupJav
  `StreamTapeMp4`, PubJav `StreamtapeUrl`). **Streamtape chặn fingerprint
  curl/.NET** (curl trả trang junk 30KB không robotlink, HttpClient exception)
  — chỉ curl-impersonate/Chrome thật qua được; server-side dựa vào fallback
  mp4 cùng phim (STserver/DoodStream).

## F12. RC4 `reverse(btoa(tsid+flag))` — họ "WPS iframe-loader" (`www.javxxx.me`, `www.javdock.com`)

**Nhận diện:** `<div id="player-wrapper" data-ts-id="<số>" data-ts-live="<base64>"
data-ts-ver="1">`, player là `iframe` do JS dựng, không có `<video>`/`<source>`.
**Ví dụ thật:** `www.javxxx.me/video/marr-014/` (tsid `570783`), theme WP `spacex`.

**Chuỗi resolve (đã đo, ĐỦ CÔNG THỨC — nhưng bị gate ở bước 2):**
1) `tsid` = `data-ts-id` (số, ví dụ `570783`).
2) `lo` = token base64 **không có trong HTML** — nằm trong mảng `reserve`, chỉ
   nhận được qua `window.postMessage` từ iframe quảng cáo `whitetrafsa`
   (`e.data.name === 'G-EPCC3CFK…m'`). Không chạy SDK quảng cáo → không có `lo`.
3) Hàm `_0xfme(tsid, lo, flag, redir)` = **RC4 thuần**:
   `key = reverse(btoa(tsid + (flag ? '1' : '0')))`, `data = atob(lo)`,
   chạy RC4 rồi `atob(kết quả)` → `u` cho URL player.
4) URL player: `https://video.javxxx.me/black.html?u=<u>` (nếu hợp lệ) hoặc
   `…/white.html?u=<u>` (`u` sai) hoặc `…/black.html?u=<location.href>` (bị ban).

```csharp
// Hàm giải tương đương _0xfme — dùng để đối chiếu, KHÔNG tự gọi được nếu thiếu `lo`
public static string FmeRcv4(string tsid, string lo, bool flag)
{
    // key = reverse(btoa(tsid + "1"|"0"))
    var keyb = Convert.ToBase64String(Encoding.UTF8.GetBytes(tsid + (flag ? "1" : "0")));
    var key = new string(keyb.ToCharArray().Reverse().ToArray());

    byte[] data;
    try { data = Convert.FromBase64String(lo); } catch { return ""; }

    var s = new byte[256];
    for (int i = 0; i < 256; i++) s[i] = (byte)i;
    int j = 0;
    for (int i = 0; i < 256; i++)
    {
        j = (j + s[i] + key[i % key.Length]) % 256;
        (s[i], s[j]) = (s[j], s[i]);
    }
    j = 0;
    var plain = new byte[data.Length];
    for (int i = 0; i < data.Length; i++)
    {
        j = (j + s[i]) % 256;
        (s[i], s[j]) = (s[j], s[i]);
        plain[i] = (byte)(data[i] ^ s[(s[i] + s[j]) % 256]);
    }
    try { return Encoding.UTF8.GetString(Convert.FromBase64String(Encoding.UTF8.GetString(plain))); }
    catch { return Encoding.UTF8.GetString(plain); }
}
```

**Hằng số đã đo:**
| thứ | giá trị | kết quả đo |
|---|---|---|
| host player | `video.javxxx.me` | root 404, `/api/play/` 405 GET / 400 POST |
| `u` sai | `black.html` → `<title>Ban</title>` | curl **5/5 impersonate** đều `Ban` (len 2650) |
| `u` = URL trang | `white.html` → `<title>Video not found</title>` | 3/3 |
| `data-mediabook` | mp4 `n*s.1024cdn.sx/censored/<id>_<CODE>.mp4` | 206 OK nhưng **chỉ 164 186 B** = clip preview |
| `data-mediabook` (biến thể) | `video.pornfhd.com/p/<2hex>/<2hex>/<slug>/preview.png` | 404 kể cả khi có Referer |
| headless + stealth | click `.play-button` → `black.html?u=<href>` | 3/3 (chrome/ua mobile + desktop, profile riêng) |

**Bẫy:**
1. **Đây là cổng quảng cáo, không phải bảo mật.** `reserve` chỉ đầy khi SDK
   `whitetrafsa` (`creative.whitetrafsa.com/widgets/v4/Universal?…campaignId=javxxx_ntv1`)
   postMessage về. Mổ file JS của widget **không thấy** chữ `lo` → token do
   server-side của họ sinh. Không thể giải offline.
2. **Không phải lỗi TLS/fingerprint.** `curl_cffi` impersonate
   `chrome124/chrome120/chrome110/safari17_0/edge99` đều trả `Ban` y hệt
   `curl` thường (len 2650). Đừng mất thêm vòng đổi UA/impersonate.
3. **`data-ts-live` KHÔNG phải `lo`.** Thử RC4 với `data-ts-live` + 43 biến thể
   khoá (`tsid`, `btoa`, `reverse`, `base64url`, `ts-ver`, `slug`…) → **0 hit**
   (tiêu chí >90% ký tự in được).
4. **`curl` bị Cloudflare chặn ~50% request** (`http=000` hoặc 403). Site này
   phải dùng `curl_cffi`/`jina`, không dùng `curl` thường.
5. **Kết luận dùng cho quyết định:** token `lo` gắn phiên/IP và ngắn hạn, lấy
   được cũng không dùng làm module. **BỎ site dạng này**, đổi site khác — đừng
   đo tiếp.

**Đo lại 2026-11-27 (đừng đo lại lần 3 — đã kiểm đủ 3 giả thuyết):**
1. `x.sh` (Chrome thật, headful, click `.play-button`, 22 s): **không** có iframe
   `video.javxxx.me` nào được chèn, `domMedia=[]`, `media=[]`. Request duy nhất
   tới player là `black.html?u=<URL trang>` (nhánh "bị ban"). Click chỉ bật
   popunder `whitetrafsa`.
2. API widget: `go.whitetrafsa.com/api/models?...` trả 1,7 KB **không** chứa
   chuỗi base64 nào ≥ 80 ký tự → token không phát qua REST của ad widget.
3. `black.html` (không `u`, hoặc `u`=URL trang, có Referer) → **200 `<title>Ban</title>` 2826 B**
   cả 2 trường hợp. Tức server player từ chối trước khi xét `u`.

→ Bản chất cổng là **adwall**: `lo` chỉ sinh sau khi ad SDK chạy xong trong
browser thật. Không phải wall về parse/TLS/DNS → tooling không gỡ được, và
token dù lấy được cũng gắn IP/phiên nên không dùng cho module.

4. **Thử "giả người" bằng Playwright (2026-11-27) — vẫn không qua:** hover đúng
   iframe `creative.whitetrafsa.com`, click `.play-button`, rồi click vào chính
   iframe quảng cáo, chờ **60 s**. Kết quả: ad creative có chạy
   (`media-hls.growcdnssedge.com/...240p.m3u8`), nhưng **0 `postMessage`**,
   **0 media từ player**; iframe player chỉ nhận `black.html?u=<URL trang>` →
   `<title>Ban</title>`. Tức ad exchange **không phát token** cho IP/geo này; site
   còn tự chèn iframe vào `blob:` URL. Đừng thử lại bằng Playwright/Chrome nữa.
Ghi chú DNS máy này: `javxxx.me` → `127.0.0.1` (lọc adult), **`www.javxxx.me`
→ IP thật** (104.26.15.222) và trả 200 bình thường.

**Biến thể dễ hơn, cùng brand nhưng KHÁC site:** `javxxx.org` (Thai, WP/Yoast,
113 post trong sitemap, 2026-11-27) **không** dùng WPS loader — mỗi bài có 1
`<iframe src="https://avsexx.online/embed/<id>">` → player JWP `vdohide` với
`window.PLAYER_CONFIG = {"vdoId":"<id>","node":{"static":"static.vdohls.com","playlist":"vdohls.com"}}`
→ playlist lấy qua API `vdohls` (cùng họ player đã có công thức). Nhưng nội dung
là OnlyFans/JAV blog Thái, không phải catalog JAV của javxxx.me.

**Đã dùng ở:** javxxx.me (dừng ở bước 2 — không lấy được `lo`), **javdock.com**
(2026-10-03 — bỏ theo kết luận F12, không đo tiếp).

**Cách nhận diện nhanh để khỏi tốn vòng:** marker HTML `id="player-wrapper"`
kèm `data-ts-live` + `data-ts-id` + `data-ts-ver="1"` + class `wps-iframe-loader`
+ `.play-button`, và trang **không có một thẻ `<iframe>`/`<video>` nào**. Gặp
marker này = họ F12 = bỏ, không cần mổ JS. Theme khác nhau (`spacex` vs `dock`)
nhưng cùng plugin WPS.

---

## F18. `vdohide` / `vdohls` (JWP wrapper) — `avsexx.online/embed/<id>`

**Nhận diện:** embed 2 KB, `window.PLAYER_CONFIG = {"vdoId":"<id>","node":{"static":"static.vdohls.com","playlist":"vdohls.com"},...}`,
script `https://asset-cdn.vdohide.com/player.min.js` (688 KB, obfuscator.io), player JWP 8.49.5.

**Chuỗi resolve (đã đo 2026-11-27, ĐỦ — không cần Chrome):**
1) `id` = `PLAYER_CONFIG.vdoId`.
2) Master: `GET https://vdohls.com/<id>/playlist.m3u8` **kèm `Referer: https://<embed-host>/`**
   → 200 `application/vnd.apple.mpegurl`. **Thiếu Referer = 403 `NoSuchKey` (Aliyun OSS)**.
3) Master có `#EXT-X-MEDIA:TYPE=AUDIO … URI="//vdohls.com/<audioId>/audio.m3u8"` và 3 variant
   `//vdohls.com/<videoId>/video.m3u8` (360/480/720). Audio **tách riêng**.
4) Variant: segment `https://vh007.xyz/<videoId>/v-<n>-v1.jpeg` — đuôi `.jpeg` nhưng bytes là
   **MPEG-TS** (`0x47`), content-type `image/jpeg` (nguỵ trang). `ffprobe seg1.ts` → h264 1280x720 OK.
5) Vì ffmpeg/hls.js từ chối `.jpeg` trong HLS (`not in allowed_segment_extensions`) → module phải
   **proxy segment qua route riêng** (hoặc rewrite sang path `.ts`), không trả m3u8 raw.

**Cần header:** Referer (embed host) cho cả master/variant/segment/audio. Không có cookie, không token.

**Đã dùng ở:** `avsexx.online` (embed của `javxxx.org`). Cùng họ: `vdohide.com` (brand chính).
