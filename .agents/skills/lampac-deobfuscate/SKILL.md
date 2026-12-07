---
name: lampac-deobfuscate
description: Giải mã nguồn player/embed để lấy URL stream thật cho module Lampac — mổ P.A.C.K.E.R base36, bundle jwplayer/CryptoJS/WebCrypto, payload AES-128-CBC dạng hex, bảng tra chuỗi shift-XOR, công thức DoodStream pass_md5, Turbo data-hash, gateway đảo token, chuỗi Plyr FIRST.playlist. Dùng khi bị 403/404 không rõ lý do, khi URL stream bị mã hoá/ẩn sau iframe, khi phải đoán xem player lấy link ở đâu, hoặc khi cần ghi lại công thức của một host mới để dùng lại. Skill này là phần lõi (luật bất di bất dịch, công cụ, bảng tra nhanh, template); công thức từng host nằm trong thư mục references, đọc theo bản đồ trong SKILL.md.
compatibility: opencode
metadata:
  project: lampac
  runtime: termux
  scope: reverse-engineering
---

# Giải mã nguồn player / embed (Lampac)

## LUẬT CỨNG: KHÔNG dùng `curl` thường (trừ khi hết cách)

Mặc định cho MỌI request ra site thật: **`curl_cffi`** `impersonate="chrome124"`.
`curl` thường chỉ hợp lệ khi: URL là `127.0.0.1`/`localhost`, đo hạ tầng thuần
(DNS / TCP / `ss` / proxy), hoặc **đã hết cách**.

```python
from curl_cffi import requests
s = requests.Session(impersonate="chrome124")
r = s.get(url, headers={"User-Agent": UA, "Referer": REF}, timeout=30)
```

Lý do (7mmtv.sx, 2026-10-17): `curl` thường trả `http=000 size=0`, HTML challenge
Cloudflare, hoặc treo tới timeout — trong khi `curl_cffi` bắn cùng URL trả HTTP 200.
`curl` fail **không** chứng minh site chặn IP, **không** chứng minh code sai.
Spam `curl` vào site còn bị siết (VH 7mmtv phải chờ nhả).

## LUẬT 60 GIÂY (chốt 2026-11-30)

Wifi giờ nhanh: **mọi test/verify/đo phải xong trong ≤ 60 giây**. Quá 60 s mà chưa ra kết
quả = **lỗi cần sửa**, không phải "chờ thêm": cấm `sleep 30/60`, cấm retry 3–10 lần, cấm
nâng timeout/ngân sách để "chắc ăn". Hết 60 s thì dừng, đổi đường đo, hoặc báo user test trực tiếp.



> **Trước khi gọi site lần 2:** nếu stream bị mã hoá/obfuscate, nạp skill `lampac-decode-offline`.
> Lưu response thô ĐÚNG 1 lần → giải mã bằng script offline → chỉ build C# khi script in `SUCCESS #EXTM3U`.
> Không thêm `Console.WriteLine` vào module để dò logic giải mã.

## Mục lục

- **OFFLINE-FIRST — giải mã trên file đã lưu (đọc trước khi curl lần 2)** — L60
- **Luật bất di bất dịch** — L72
- **Công cụ** — L139
  - **js-beautify — nặn JS obfuscated đọc được ngay** — L141
- **Bản đồ tài liệu tham chiếu** — L214
- **F10. Bảng server đã giải được (tra nhanh khi gặp lại)** — L228

---

## Khi nào dùng

Skill này dành cho **một việc duy nhất**: biến "player mà tôi không hiểu" thành
"một hàm `Resolve()` trong C#". Dùng khi:

- Trang player không chứa link stream rõ ràng, hoặc chứa link **sai** (decoy).
- API trả về payload mã hoá (hex, base64, chuỗi ngẫu nhiên) thay vì JSON.
- Bundle JS bị obfuscate: P.A.C.K.E.R, string table xoay, `charCodeAt` loạn.
- Cần biết **player thật sự lấy link từ đâu** để không đoán mò theo pattern.
- Vừa giải được host mới → **phải ghi lại công thức** (xem cuối file).

Skill `lampac-adult-module` lo phần còn lại: dựng `manifest/ModInit/Service/Controller`,
menu, danh mục, phân trang, cache, deploy. **Gặp host mới thì load cả hai skill.**

## OFFLINE-FIRST — giải mã trên file đã lưu (đọc trước khi curl lần 2)

Không curl lặp để "mò" công thức. Quy trình chuẩn (tool nằm trong skill `lampac-decode-offline`):

1. `capture_oneshot.py --host ... --detail ...` → lấy **1 lần**: detail, player **mọi server**,
   embed của từng host, JS bundle. Ra `index.json` + file thô.
2. `decode_probe.js --dir <sample>` → thử chain: raw URL → base64 → base64+XOR (brute 256 key)
   → hex → hex+XOR → packer → rot13; in `SUCCESS #EXTM3U` kèm 8 dòng đầu.
3. Packer: `unpack_packer.js <file.js> > unpacked.js` rồi `grep` trên bản đã giải.
4. Chỉ curl lại khi **thiếu đúng 1 file** (nói rõ thiếu gì), không tải lại cả site.
5. Công thức chỉ được port sang C# **sau khi** script offline in `SUCCESS`.

## Luật bất di bất dịch

1. **Không đoán URL stream theo pattern.** `/t/<id>` → `cdn/data{N}/{id}/{id}.m3u8`
   là **sai 100%** — ở JavGuru id thật là `6ab6cef31bf74` khác hẳn id trên URL
   `6ab6dfae3d2c8`. Đọc từ trang player/API thật. Dùng 404 để kết luận "video đã
   bị xoá" là sai: video vẫn xem bình thường trên web.
2. **Đo trước, đừng kết luận từ `file` hay 4 byte đầu.** Một số CDN gắn tiền tố
   ảnh vào segment: `file` báo `PNG image data`, `Content-Type: image/png`, magic
   `89 50 4E 47` — nhưng phần còn lại là MPEG-TS thật (`TS_offset=941`, sau đó
   còn 2447 gói TS hợp lệ). Phải dò cấu trúc:
   ```js
   // quét byte 0x47 cách nhau 188
   function findTsOffset(bytes) {
     const P = 188, N = 5;
     if (!bytes || bytes.length < P * N) return -1;
     const limit = Math.min(bytes.length - P * N, 16 * 1024);
     for (let o = 0; o <= limit; o++) {
       let ok = true;
       for (let p = 0; p < N; p++) if (bytes[o + p * P] !== 0x47) { ok = false; break; }
       if (ok) return o;
     }
     return -1;
   }
   ```
   Ba trạng thái đã gặp, đừng nhầm:
   | magic | nghĩa là |
   |---|---|
   | `\0\0\0\x20 ftyp…` | MP4 / fMP4 thật |
   | `47` lặp 188 byte | MPEG-TS thật |
   | `89 50 4E 47` | **PNG decoy** đứng đầu TS, cắt bỏ rồi dò lại |
   | `\0\0\x18\x08 moof` | fMP4 fragment (`moof`), bình thường với HLS CMAF |
   | `ftyp` nhưng `Content-Type: text/css` | TS bị CDN gắn nhầm mime, **vẫn phát được** |

   Cắt **phía server** khi module tự relay (client không có loader cắt sẵn, vd
   module C# thuần) — trả TS thuần thay vì để player tự bỏ rác đầu:
   ```csharp
   static byte[] StripPngPrefix(byte[] b) {
       if (b.Length < 188 * 5 || b[0] != 0x89) return b;          // không phải PNG
       for (int o = 0; o < Math.Min(4096, b.Length - 188 * 4); o++)
           if (b[o] == 0x47 && b[o+188] == 0x47 && b[o+376] == 0x47 && b[o+564] == 0x47)
               return b[o..];
       return b;
   }
   ```
   Verify sau khi cắt: đếm `b[i*188] != 0x47` phải = 0 (Sotuka/`p16-oec-sg.ibyteimg.com`:
   1.200.380 B → 6.385 gói, `sync_bad=0`; ở đó **mọi** segment bị bọc vỏ PNG 1×1
   offset 82 + `content-type: image/png`, nên đừng tin header).
3. **Hỏi user trước khi tự dựng công cụ.** Bookmarklet/script của user là nguồn
   đối chiếu đắt giá nhất — nó đã chạy được thứ bạn đang tìm (ở JavGuru chính
   `UvdPngStripLoader` trong `bookmarklet.js` lộ ra toàn bộ cơ chế PNG prefix sau
   khi tôi đoán sai nhiều vòng).
4. **Đo mọi host **song song** (`Task.WhenAll`), không tuần tự.** StreamHG có 3
   master trên 3 host và chết không theo quy luật: tuần tự 3×3s×2 = 18s rồi vẫn
   503, song song một vòng + một vòng verify playlist = ~9s.
   - vòng 1: probe **tất cả** master, marker `#EXTM3U`;
   - vòng 2: probe playlist media của variant cao nhất, marker `#EXTINF` — vì
     `hls3` master 200 nhưng playlist 403 (biến thể thiếu token), không kiểm
     playlist thì tra ra link chết;
   - lấy theo thứ tự ưu tiên đã sắp, đừng lấy kẻ nào về trước.
5. **Số lần thử của probe phải BẰNG số lần thử của resolve.** Gateway hay trả
   `520` với thân 16 byte. Probe 2 lần thì rỗng → route rơi về `.m3u8` →
   resolve (4 lần) ra mp4 → app báo `no EXTM3U delimiter`.
6. **Đừng để 1 server chết nuốt deadline của server sau.** Mỗi server một
   `sub-deadline` (12s), cả chuỗi một deadline (20s), trong khi Lampa bỏ ở 30s.
7. **Cấm test bậy.** `206` + `#EXTM3U` **không phải** là chứng minh phát được.
   Bằng chứng thật: `Content-Range: bytes 0-1000/485152673` + magic `ftypisom`.

## Công cụ

### js-beautify — nặn JS obfuscated đọc được ngay

Cài 1 lần, dùng mọi lúc:
```bash
npm install -g js-beautify   # ~2s, version 2.x
```

Dùng:
```bash
# Từ stdin (pipe từ grep/curl)
grep -oP '(?<=var p=")[^"]+' page.html | js-beautify --type js

# Từ file
js-beautify --type js obfuscated.js

# Ghép với eprobe: unpack packer → nặn đẹp
eprobe "URL" | grep -o 'e(function(p,a,c,k,e,d){.*})' | js-beautify --type js
```

⚠️ **js-beautify chỉ nặn cú pháp** — không giải P.A.C.K.E.R (thay thế token).
Phải kết hợp với `js-vm` / `node -e` để chạy packer thật (xem F1).

```bash
# eprobe — tool chính: đi hết chuỗi gateway → 302 → unpack packer →
# in var links / jwplayer file → probe từng master (http2 rồi http1.1) →
# tải 1 segment đầu + đo tốc độ
eprobe "https://jav.guru/1056004/ome-718-.../"     # liet ke server + iframe
eprobe "https://jav.guru/searcho/?xr=61333..."      # soi 1 server: links, variants, toc do seg
```
Script: `~/lampac-native/bin/embed-probe.js`, chạy bằng `~/lampac-native/node-bin/node`.

```bash
# jina — đọc trang/JS khi curl bị chặn (skill jina-reader-direct)
jina "https://site/page" html
```

```bash
# mổ 1 đoạn bundle tại offset biết, không chạy code
~/lampac-native/node-bin/node -e '
const s=require("fs").readFileSync("bundle.plain.js","utf8");
console.log(s.slice(949600,950700));'

# eval(function(h,u,n,t,e,r){...}) -> lay SOURCE DA DECODE ma khong chay code
# thay chu "eval" dau bang "__cap"
```

Termux không có browser binary (chỉ có APK `com.android.chrome`). Canary cho
Chrome: `~/lampac-native/chrome/chrome --version` — nếu chết vì
`libglib/libnspr ... cannot open` thì đừng đụng, xem skill module mục môi trường.

---

# Bảng tra nhanh: dấu hiệu → công thức

| Dấu hiệu trong HTML/JS | Công thức | Mục |
|---|---|---|
| `eval(function(p,a,c,k,e,d){...}('<code>',36,498,'<t>'.split('\|')))` | **P.A.C.K.E.R base36** | F1 |
| thân packer giải ra `var links={"hls4":…,"hls3":…,"hls2":…}` | ưu tiên `hls4>hls3>hls2`, hls4 là **path relative** | F1 |
| `data-hash="<master.m3u8>"` | **Turbo** — HLS, 2 level, tách variant ở server | F6 |
| thân embed chứa `pass_md5/<hash>/<token>` | **DoodStream** | F5 |
| `player.upn.one/#<id>` hoặc `stb.strp2p.com/#<id>` | **UPN/PP** — API trả hex, AES-128-CBC | F2 |
| `playmate.to/embed/<id>` | **Playmate** — POST `/api/s`, field `sx` | F4 |
| `iframe_url` base64 → `/searcho/?<r>d=<tok>` | **JavGuru gateway** — đảo token → `?<r>r=<rev>` | F7 |
| `var FIRST.playlist` → `/tb_playlist.php?t=` | **JavHDz / savedvids** (Plyr) | F9 |
| `/vd/<TOKEN>/master.m3u8`, SSR không có URL | **VidFast** (chưa xong) | F8 |
| `data-embed` / `data-embeds` base64 (1 hoặc JSON array) | giải base64, lọc host theo bảng server | F10 |
| `robotlink.innerHTML = 'A'+('B').substring(n)` trong embed `streamtape.com` | **StreamTape** — token script mới, `div` là token cũ chết `500` | F17c |
| gateway trả `window.location.href='https://<host>/e/<id>'` rồi Chrome báo `ERR_BLOCKED_BY_CLIENT` | **VOE** — quyết redirect ở server, Chrome vào thẳng host | F17b3 |
| `mvarr['37_1']=[[…]]` / `['38_1']` / `['42_1']` + biến `hcdeedg252`, `hadeedg252` (7mmtv) | **mvarr + `decr_sun` base-N + AES-128-CBC** — SW / SP / VH | F19 |
| `const datas = "<base64>"` trên `player.abyssplayer.com/<code>`, server `data-server-type="abyss"` | **Abyss** — base64 → `media` AES-256-CTR, file mp4 **chỉ 64 KB đầu** mã hoá | F20 |
| `data-id` trên `<video id="video-player">` + `/decryptor.wasm` + `EncryptedHFPlayer` + `/watch?token=` | **JavQuick** — AES-128-CTR, key hardcode trong wasm, counter reset mỗi 6 MB | F21 |

---


## Bản đồ tài liệu tham chiếu

Các file nằm trong `references/` cùng thư mục với SKILL.md này. Dùng bảng tra nhanh ở trên để biết công thức nào, rồi chỉ đọc đúng file đó.

| Dấu hiệu / host | Đọc file |
|---|---|
| `eval(function(p,a,c,k,e,d)`, `player.upn.one`/`stb.strp2p.com`, chuỗi shift-XOR (F1, F2, F3) | `references/packer-upn-xor.md` |
| `playmate.to`, `pass_md5` (DoodStream), `data-hash` (Turbo), gateway JavGuru đảo token (F4–F7) | `references/playmate-dood-turbo-javguru.md` |
| VidFast, `FIRST.playlist` (JavHDz), RC4 `reverse(btoa(...))` họ WPS (F8, F9, F9b, F12) | `references/vidfast-javhdz-rc4.md` |
| JavCt POST + xor base64, `sexvietdam.blog`, Blogger `video.g?token=`, gateway `source=` + JWPlayer (F11, F13, F14, F15) | `references/gateways-blogger.md` |
| SupJav và ba nút FST/ST/VOE, StreamTape, VOE, LuluStream, F4 (F17 và các mục con) | `references/supjav.md` |
| DuJav (`uncenxcdn`, `helvid`) và Manko (`xn-codec`, Wasabi) (F16, F18) | `references/dujav-manko.md` |
| 7mmtv.sx: `mvarr`, `decr_sun` base-N, AES-128-CBC (F19) | `references/sevenmm.md` |
| `const datas`, `player.abyssplayer.com`, mp4 64 KB đầu mã hoá (F20) | `references/abyss.md` |
| `data-id` + `/decryptor.wasm` + `EncryptedHFPlayer` (F21) | `references/javquick.md` |
| `data-vnfo` + `/cdn/…vid` → `/cdn8/<b64>` (Sxyprn) (F22) | `references/sxyprn-cdn8.md` |

## F10. Bảng server đã giải được (tra nhanh khi gặp lại)

| nút / host embed | họ | dạng | cách resolve |
|---|---|---|---|
| `dooood.com/e/<id>`, `vide0.net/e/<id>` | DoodStream | mp4 | **F5** + Referer per-resolve |
| `playmogo.com/e/<id>` | DoodStream | mp4 | **F5** (token dùng 1 lần) |
| `turbovid.vip/t/<id>`, `turboviplay.com/t/<id>` | Turbo | **đa dạng** | **F6** `data-hash` trước, `urlPlay` sau |
| `cloudwish.xyz/e/<id>`, `mycloudz.cc/v/<id>` | StreamHG clone | HLS packer | **F1** + `var links`, probe hết key (hls4 thường relative) |
| `ryderjet.com/v/<id>` | StreamHG clone | HLS packer | **F1** + `var links`, probe hết key |
| `fc2stream.tv/e/<id>` (nút **FST** trên SupJav) | StreamHG clone | HLS packer | **F1** + **F17** — `hls2` sống, `hls3` bị CF ban. Master 3 variant 852/720/1080 |
| `javclan.com`, `hicherri.com/e/<id>` | StreamHG | HLS | **F1** |
| `maxstream.org`, `streamhihi.com` → `*.tnmr.org` | AlanDek | HLS packer | **F1** |
| `player.upn.one/#<id>`, `stb.strp2p.com/#<id>` | UPN/PP | HLS fMP4 | **F2** AES-128-CBC hex |
| `playmate.to/embed/<id>` | Playmate | HLS MPEG-TS | **F4** POST `/api/s` |
| `stream*.javhdz.today`, `worker*.savedvids.com` | Plyr | HLS 1 level | **F9** |
| `lk1.supremejav.com/supjav.php?l=<hash>` | SupJav | HLS | theme `base.js` → `JumpChain()` → đảo hash → `?c=<rev>` 302 → turbo / voe |
| `streambeast.upn.one/#…` | UPN | — | link nằm sau `#`, player tự gọi API — dùng **F2** |
| `<host>.top/vd/<TOKEN>/` | VidFast | HLS | **F8** — chưa xong |
| `video.javxxx.me/black.html?u=…` | WPS iframe-loader | HLS | **F12** — **bỏ**, token `lo` do ad SDK sinh, IP-bound; **đo lại 2026-11-27: adwall thật (Chrome thật không chèn iframe, `black.html` luôn `Ban`)** |
| `www.javdock.com` (`data-ts-*`, theme `dock`) | WPS iframe-loader | HLS | **F12** — **bỏ**, cùng họ javxxx.me |
| `www.sxyprn.com` (`data-vnfo` `/cdn/…vid`) | Sxyprn | **mp4** (302 → trafficdeposit) | **F22** — `t[1]+="8/"+b64(sum,sig)`; path ký lại mỗi lần tải trang, không cần Referer/cookie |
| `go.qooglevideo.shop/x/<b64>.html`, `s63.gun1.lat/stream/<b64>.html` | Gateway JWPlayer | HLS | **F15** `source='…'` → `sources:[{file}]` |
| `vidss.cyou/watch/<id>.html` → `ww1.gun.lat/xfast2/…m3u8` | Gateway XOR-base64 | HLS | **F15** `file_play=_dec(enc,key)` |
| `streamtape.com/e/<id>`, `strtape.cloud/e/<id>` (nút **ST** trên SupJav) | StreamTape | mp4 | **F17c** — token lấy ở **nhánh script**, không phải `div`; không fetch lại `/e/<id>` (404); follow 302 → CDN |
| `voe.sx/e/<code>` → host VOE xoay tên (`teresapoliticallearn.com`, `xampde4yuylx`…) (nút **VOE** trên SupJav) | VOE | HLS 1 variant | **F17b3** — quyết chuỗi redirect ở server, Chrome vào thẳng host VOE; proxy **bắt buộc có UA** |
| `/watch/t/<token>` → `PLAYER_CONFIG.m3u8` trên `helvid.com/m/…` (DuJav) | helvid | HLS master 1080p | **F16** — play page `upload18.org` lấy cookie `u18ps`, Referer u18 + cookie vào mọi fetch; URL bind IP, resolve và phát cùng egress. **UA-bind: xem F18** (resolve UA phải == proxy UA, sai là 404) |
| `player.abyssplayer.com/<code>` (server **Abyss** trên vietmup) | Abyss | **mp4** (1 file, 720p+1080p) | **F20** — `datas` base64 → `media` AES-256-CTR (`md5hex(uid:slug:md5_id)`); file CDN **chỉ 64 KB đầu** bị XOR, phần còn lại plaintext. KHÔNG dò biên theo box |
| `javquick.com` — `<video data-id>` + `/decryptor.wasm` (player `EncryptedHFPlayer`) | JavQuick | fMP4/progressive **mp4** nhiều part | **F21** — AES-128-CTR, key = ASCII `7ExuG3hz8CGdVZ5s` (hardcode trong wasm), counter = IV ASCII + `(offset % 6291456)/16`; `/watch` có thể trả URL mp4 plaintext |

---


# Template: ghi lại công thức host mới

**Bắt buộc.** Gặp host mới là giải xong thì điền ngay vào đây, cùng file này.
Không ghi thì lần sau sẽ đoán lại từ đầu, và mỗi module lại mất 3–5 vòng.

```markdown
## F<N>. <Tên> — <một câu>

**Nhận diện:** <dấu hiệu trong HTML/JS, KHÔNG dựa vào tên host>
**Ví dụ thật:** <URL đã gặp>

**Chuỗi resolve:**
1) <bước, method + URL + header + body>
2) <bước giải mã: thuật toán + hằng số đã đo>
3) <bước lấy URL cuối>

```csharp
<copy nguyên hàm vào Service.cs được, chạy được>
```

**Hằng số đã đo:** <bảng — chỉ ghi cái đã ĐO, ghi kèm tỉ lệ thành công>
| thứ | giá trị | kết quả đo |

**Bẫy:**
1. <bẫy đã dính + nguyên nhân>
...

**Đã dùng ở:** <danh sách module đã áp dụng, để biết đây là công thức chung>
```

Checklist trước khi coi là xong:

- [ ] Công thức chạy **end-to-end qua proxy của Lampac**, không chỉ 200 upstream.
- [ ] Đo từng field/nhánh, ghi **tỉ lệ thành công** (vd `cfNative 200 4/4`,
      `source 0/4`) — đừng chỉ ghi cái đang chạy.
- [ ] Chạy trên **ít nhất 2 phim** khác nhau để chắc hằng số không đổi theo phim.
- [ ] Segment/variant thật sự tải được (kiểm magic, không chỉ status code).
- [ ] Ghi rõ cái **không** dùng được và vì sao (`source` chết, `cf` 403) — để
      không ai đoán lại.
- [ ] Bẫy nào đã dính → ghi vào mục **Bẫy**, kèm nguyên nhân gốc.
- [ ] Nếu áp lại lần 2 lên site khác mà **không sửa một dòng** → bổ sung dòng
      "Đã dùng ở: …" để chứng minh đây là công thức chung.
